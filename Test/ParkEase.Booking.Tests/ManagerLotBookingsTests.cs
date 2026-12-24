using System.Text.Json;
using AutoMapper;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using ParkEase.Booking.API.Json;
using ParkEase.Booking.Application.DTOs;
using ParkEase.Booking.Application.Interfaces;
using ParkEase.Booking.Application.Mappings;
using ParkEase.Booking.Application.Sagas;
using ParkEase.Booking.Application.Services;
using ParkEase.Booking.Application.Validators;
using ParkEase.Booking.Domain.Entities;
using ParkEase.Booking.Domain.Enums;
using ParkEase.Booking.Domain.Interfaces;

namespace ParkEase.Booking.Tests;

[TestFixture]
public class ManagerLotBookingsTests
{
    private static readonly DateTime Now       = new(2026, 11, 2, 12, 0, 0, DateTimeKind.Utc);
    private static readonly Guid     ManagerId = Guid.NewGuid();
    private static readonly Guid     OtherMgr  = Guid.NewGuid();
    private static readonly Guid     LotId     = Guid.NewGuid();

    private Mock<IBookingRepository> _repo = null!;
    private Mock<ILotServiceClient>  _lots = null!;
    private IMapper                  _mapper = null!;
    private BookingService           _service = null!;

    [SetUp]
    public void SetUp()
    {
        _repo = new Mock<IBookingRepository>();
        _lots = new Mock<ILotServiceClient>();
        _lots.Setup(l => l.GetLotAsync(LotId, It.IsAny<CancellationToken>()))
             .ReturnsAsync(new LotDto(LotId, ManagerId, true, true, 10, 5, "Lot"));
        _repo.Setup(r => r.GetByLotPagedAsync(It.IsAny<Guid>(), It.IsAny<BookingStatus?>(),
                 It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
             .ReturnsAsync(new List<BookingEntity>());

        _mapper = new MapperConfiguration(
            cfg => cfg.AddProfile<BookingProfile>(), NullLoggerFactory.Instance).CreateMapper();

        _service = new BookingService(
            _repo.Object, Mock.Of<ISpotServiceClient>(), Mock.Of<IVehicleServiceClient>(), _lots.Object,
            Mock.Of<ISagaTrigger>(), Mock.Of<IDistributedCache>(), _mapper, NullLogger<BookingService>.Instance,
            new BookingCreationValidator(new BookingRulesOptions(), new FixedClock(Now)),
            new BookingRulesOptions());
    }

    private static BookingEntity Booking(BookingStatus status, CancellationReason? reason = null,
        string? spot = "A-1", string? plate = "KA01AB1234")
    {
        var b = BookingEntity.Create(Guid.NewGuid(), LotId, Guid.NewGuid(), Guid.NewGuid(), VehicleType.FourWheeler,
            Now.AddMinutes(10), 25.5m, Guid.NewGuid().ToString(), "Lot", spot, "Regular", plate);
        switch (status)
        {
            case BookingStatus.Confirmed: b.Confirm(); break;
            case BookingStatus.CheckedIn: b.Confirm(); b.CheckIn(); break;
            case BookingStatus.Completed: b.Confirm(); b.CheckIn(); b.Complete(25.5m); break;
            case BookingStatus.NoShow:    b.Confirm(); b.MarkNoShow(); break;
            case BookingStatus.Cancelled: b.Cancel("free text secret", reason ?? CancellationReason.Other); break;
        }
        return b;
    }

    // ── The manager of a booking (asked by Payment, PD-07) ───────────────────

    [Test]
    public async Task ManagerOfABooking_IsTheManagerOfItsLot_AndUnknownWhenEitherIsMissing()
    {
        var booking = Booking(BookingStatus.Confirmed);
        _repo.Setup(r => r.GetByIdAsync(booking.BookingId, It.IsAny<CancellationToken>())).ReturnsAsync(booking);

        Assert.That(await _service.GetManagerIdAsync(booking.BookingId), Is.EqualTo(ManagerId));
        Assert.That(await _service.GetManagerIdAsync(Guid.NewGuid()), Is.Null);

        _lots.Setup(l => l.GetLotAsync(LotId, It.IsAny<CancellationToken>())).ReturnsAsync((LotDto?)null);
        Assert.That(await _service.GetManagerIdAsync(booking.BookingId), Is.Null);
    }

    // ── Ownership ────────────────────────────────────────────────────────────

    [Test]
    public async Task Owner_GetsBookingsOfTheirLot()
    {
        var b = Booking(BookingStatus.Confirmed);
        _repo.Setup(r => r.GetByLotPagedAsync(LotId, null, 1, 20, It.IsAny<CancellationToken>()))
             .ReturnsAsync(new List<BookingEntity> { b });

        var result = await _service.GetByLotAsync(LotId, ManagerId, null, 1, 20);

        Assert.That(result, Has.Count.EqualTo(1));
        Assert.That(result[0].BookingId, Is.EqualTo(b.BookingId));
        Assert.That(result[0].Status, Is.EqualTo("Confirmed"));
    }

    [Test]
    public void OtherManagersLot_LooksExactlyLikeMissingLot()
    {
        var missingId = Guid.NewGuid();
        _lots.Setup(l => l.GetLotAsync(missingId, It.IsAny<CancellationToken>())).ReturnsAsync((LotDto?)null);

        var notOwner = Assert.ThrowsAsync<KeyNotFoundException>(
            () => _service.GetByLotAsync(LotId, OtherMgr, null, 1, 20))!;
        var missing = Assert.ThrowsAsync<KeyNotFoundException>(
            () => _service.GetByLotAsync(missingId, OtherMgr, null, 1, 20))!;

        Assert.That(notOwner.Message, Is.EqualTo(missing.Message.Replace(missingId.ToString(), LotId.ToString())));
        Assert.That(notOwner.Message, Is.EqualTo($"Lot '{LotId}' not found."));
        _repo.Verify(r => r.GetByLotPagedAsync(It.IsAny<Guid>(), It.IsAny<BookingStatus?>(),
            It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public void LotLookupFailure_FailsClosed_AndNeverQueriesRepository()
    {
        _lots.Setup(l => l.GetLotAsync(LotId, It.IsAny<CancellationToken>()))
             .ThrowsAsync(new InvalidOperationException("lot service down"));

        Assert.ThrowsAsync<InvalidOperationException>(
            () => _service.GetByLotAsync(LotId, ManagerId, null, 1, 20));

        _repo.Verify(r => r.GetByLotPagedAsync(It.IsAny<Guid>(), It.IsAny<BookingStatus?>(),
            It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    // ── Status filter ────────────────────────────────────────────────────────

    [TestCase("Pending")]
    [TestCase("pending")]
    [TestCase("Bogus")]
    [TestCase("Confirmed; DROP TABLE")]
    public void PendingOrUnknownStatus_Is400_WithoutEchoingInput(string status)
    {
        var ex = Assert.Throws<ArgumentException>(
            () => _service.GetByLotAsync(LotId, ManagerId, status, 1, 20).GetAwaiter().GetResult())!;

        Assert.That(ex.Message, Is.EqualTo("Unknown status filter."));
        _repo.Verify(r => r.GetByLotPagedAsync(It.IsAny<Guid>(), It.IsAny<BookingStatus?>(),
            It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [TestCase("Confirmed",  BookingStatus.Confirmed)]
    [TestCase("CheckedIn",  BookingStatus.CheckedIn)]
    [TestCase("Completed",  BookingStatus.Completed)]
    [TestCase("Cancelled",  BookingStatus.Cancelled)]
    [TestCase("NoShow",     BookingStatus.NoShow)]
    [TestCase("cAnCeLLeD",  BookingStatus.Cancelled)]
    [TestCase("CHECKEDIN",  BookingStatus.CheckedIn)]
    [TestCase(" noshow ",   BookingStatus.NoShow)]
    public async Task ValidStatus_IsPassedToTheQuery_CaseInsensitively(string input, BookingStatus expected)
    {
        await _service.GetByLotAsync(LotId, ManagerId, input, 1, 20);

        _repo.Verify(r => r.GetByLotPagedAsync(LotId, expected, 1, 20, It.IsAny<CancellationToken>()), Times.Once);
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("  ")]
    public async Task NoStatus_PassesNullFilter(string? input)
    {
        await _service.GetByLotAsync(LotId, ManagerId, input, 1, 20);

        _repo.Verify(r => r.GetByLotPagedAsync(LotId, null, 1, 20, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task ServiceNeverAsksRepositoryForPending_AndNeverUsesOldUnfilteredQuery()
    {
        foreach (var s in new string?[] { null, "Confirmed", "Cancelled" })
            await _service.GetByLotAsync(LotId, ManagerId, s, 1, 20);

        _repo.Verify(r => r.GetByLotPagedAsync(It.IsAny<Guid>(), BookingStatus.Pending,
            It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
        _repo.Verify(r => r.GetByLotIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    // ── Paging ───────────────────────────────────────────────────────────────

    [TestCase(0, 0, 1, 1)]
    [TestCase(-5, -1, 1, 1)]
    [TestCase(0, 500, 1, 50)]
    [TestCase(3, 50, 3, 50)]
    [TestCase(2, 51, 2, 50)]
    [TestCase(2, 20, 2, 20)]
    public async Task PageAndPageSize_AreClamped(int page, int size, int expectedPage, int expectedSize)
    {
        await _service.GetByLotAsync(LotId, ManagerId, null, page, size);

        _repo.Verify(r => r.GetByLotPagedAsync(LotId, null, expectedPage, expectedSize,
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task Order_FromRepository_IsPreserved()
    {
        var first  = Booking(BookingStatus.Confirmed);
        var second = Booking(BookingStatus.Completed);
        _repo.Setup(r => r.GetByLotPagedAsync(LotId, null, 1, 20, It.IsAny<CancellationToken>()))
             .ReturnsAsync(new List<BookingEntity> { first, second });

        var result = await _service.GetByLotAsync(LotId, ManagerId, null, 1, 20);

        Assert.That(result.Select(r => r.BookingId), Is.EqualTo(new[] { first.BookingId, second.BookingId }));
    }

    // ── Query shape (database side) ──────────────────────────────────────────
    // No EF in-memory/SQLite package is available to this project, so the query's WHERE / ORDER BY / paging
    // text is checked against the repository source contract instead of being executed.

    [Test]
    public void RepositoryQuery_FiltersPendingOrdersAndPagesInTheDatabase()
    {
        var path = FindFile("ParkEase.Booking.Infrastructure", "Data", "Repositories", "BookingRepository.cs");
        var src  = File.ReadAllText(path);
        var body = src[src.IndexOf("GetByLotPagedAsync", StringComparison.Ordinal)..];

        Assert.That(body, Does.Contain("b.Status != BookingStatus.Pending"));
        Assert.That(body, Does.Contain(".OrderByDescending(b => b.CreatedAt)"));
        Assert.That(body, Does.Contain(".ThenBy(b => b.BookingId)"));
        Assert.That(body, Does.Contain(".Skip((page - 1) * pageSize)"));
        Assert.That(body, Does.Contain(".Take(pageSize)"));
        Assert.That(body.IndexOf("ToListAsync", StringComparison.Ordinal),
            Is.GreaterThan(body.IndexOf(".Take(pageSize)", StringComparison.Ordinal)),
            "materialisation must come after filtering and paging");
    }

    private static string FindFile(params string[] parts)
    {
        var dir = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(new[] { dir.FullName, "src", "Services", "ParkEase.Booking" }.Concat(parts).ToArray());
            if (File.Exists(candidate)) return candidate;
            dir = dir.Parent;
        }
        Assert.Inconclusive("Repository source not found from the test directory.");
        return string.Empty;
    }

    // ── Response shape ───────────────────────────────────────────────────────

    private JsonSerializerOptions MvcJson()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddControllers().AddUtcDateTimeConverter();
        return services.BuildServiceProvider().GetRequiredService<IOptions<JsonOptions>>().Value.JsonSerializerOptions;
    }

    [Test]
    public void ResponseJson_HasNoDriverVehiclePaymentOrIdempotencyData_AndTimesCarryZ()
    {
        var row  = _mapper.Map<ManagerLotBookingResponse>(Booking(BookingStatus.Confirmed));
        var json = JsonSerializer.Serialize(row, MvcJson());

        foreach (var forbidden in new[] { "driverId", "vehicleId", "paymentDueAt", "idempotencyKey" })
            Assert.That(json, Does.Not.Contain(forbidden).IgnoreCase, forbidden);

        using var doc = JsonDocument.Parse(json);
        var names = doc.RootElement.EnumerateObject().Select(p => p.Name).ToArray();
        Assert.That(names, Is.EquivalentTo(new[]
            { "bookingId", "spotNumber", "plateNumber", "startTime", "totalAmount", "status", "cancelReason" }));
        Assert.That(doc.RootElement.GetProperty("startTime").GetString(), Does.EndWith("Z"));
    }

    [Test]
    public void OldBookingWithoutSnapshot_MapsNullSpotAndPlate()
    {
        var old = Booking(BookingStatus.Confirmed, spot: null, plate: null);

        var row = _mapper.Map<ManagerLotBookingResponse>(old);

        Assert.That(row.SpotNumber, Is.Null);
        Assert.That(row.PlateNumber, Is.Null);
    }

    [TestCase(CancellationReason.DriverCancelled)]
    [TestCase(CancellationReason.PaymentTimeout)]
    [TestCase(CancellationReason.PaymentFailed)]
    [TestCase(CancellationReason.SpotUnavailable)]
    [TestCase(CancellationReason.Other)]
    public void CancelReason_MatchesDriverMapping_AndIsNeverFreeText(CancellationReason code)
    {
        var b = Booking(BookingStatus.Cancelled, code);

        var manager = _mapper.Map<ManagerLotBookingResponse>(b);
        var driver  = _mapper.Map<BookingResponse>(b);

        Assert.That(manager.CancelReason, Is.EqualTo(code.ToString()));
        Assert.That(manager.CancelReason, Is.EqualTo(driver.CancelReason));
        Assert.That(JsonSerializer.Serialize(manager), Does.Not.Contain("secret"));
    }

    [TestCase(BookingStatus.Confirmed)]
    [TestCase(BookingStatus.CheckedIn)]
    [TestCase(BookingStatus.Completed)]
    [TestCase(BookingStatus.NoShow)]
    public void CancelReason_IsNullUnlessCancelled(BookingStatus status)
    {
        var row = _mapper.Map<ManagerLotBookingResponse>(Booking(status));

        Assert.That(row.CancelReason, Is.Null);
        Assert.That(row.Status, Is.EqualTo(status.ToString()));
    }
}
