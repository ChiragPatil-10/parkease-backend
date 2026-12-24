using System.Text.Json;
using AutoMapper;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using ParkEase.Booking.API.Middleware;
using ParkEase.Booking.Application.Interfaces;
using ParkEase.Booking.Application.Mappings;
using ParkEase.Booking.Application.Sagas;
using ParkEase.Booking.Application.Services;
using ParkEase.Booking.Application.Validators;
using ParkEase.Booking.Domain.Entities;
using ParkEase.Booking.Domain.Enums;
using ParkEase.Booking.Domain.Interfaces;

namespace ParkEase.Booking.Tests;

/// <summary>
/// A booking that belongs to another driver must look exactly like a booking that does not exist
/// (same exception, same message, 404) and must never trigger a spot call or saga command.
/// </summary>
[TestFixture]
public class BookingOwnershipTests
{
    private static readonly DateTime Now     = new(2026, 10, 27, 12, 0, 0, DateTimeKind.Utc);
    private static readonly Guid     OwnerId = Guid.NewGuid();
    private static readonly Guid     OtherId = Guid.NewGuid();

    private Mock<IBookingRepository> _repo = null!;
    private Mock<ISpotServiceClient> _spots = null!;
    private Mock<ISagaTrigger>       _saga = null!;
    private BookingService           _service = null!;
    private BookingEntity            _booking = null!;

    [SetUp]
    public void SetUp()
    {
        _repo  = new Mock<IBookingRepository>();
        _spots = new Mock<ISpotServiceClient>();
        _saga  = new Mock<ISagaTrigger>();

        // Confirmed, so a successful owner call could really check in / check out / cancel.
        _booking = BookingEntity.Create(OwnerId, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            VehicleType.FourWheeler, Now.AddMinutes(10), 20m, Guid.NewGuid().ToString());
        _booking.Confirm();

        _repo.Setup(r => r.GetByIdAsync(_booking.BookingId, It.IsAny<CancellationToken>())).ReturnsAsync(_booking);
        _repo.Setup(r => r.GetByIdAsync(It.Is<Guid>(g => g != _booking.BookingId), It.IsAny<CancellationToken>()))
             .ReturnsAsync((BookingEntity?)null);

        var mapper = new MapperConfiguration(
            cfg => cfg.AddProfile<BookingProfile>(), NullLoggerFactory.Instance).CreateMapper();

        _service = new BookingService(
            _repo.Object, _spots.Object, Mock.Of<IVehicleServiceClient>(), Mock.Of<ILotServiceClient>(), _saga.Object,
            Mock.Of<IDistributedCache>(), mapper, NullLogger<BookingService>.Instance,
            new BookingCreationValidator(new BookingRulesOptions(), new FixedClock(Now)),
            new BookingRulesOptions());
    }

    private static readonly (string Name, Func<BookingService, Guid, Guid, Task> Call)[] Calls =
    {
        ("GetById",  (s, id, who) => s.GetByIdAsync(id, who)),
        ("CheckIn",  (s, id, who) => s.CheckInAsync(id, who)),
        ("CheckOut", (s, id, who) => s.CheckOutAsync(id, who)),
        ("Cancel",   (s, id, who) => s.CancelAsync(id, who, "changed my mind")),
    };

    private static IEnumerable<TestCaseData> AllCalls() =>
        Calls.Select(c => new TestCaseData(c.Call).SetName($"{c.Name}_NonOwner_LooksLikeNotFound"));

    [TestCaseSource(nameof(AllCalls))]
    public void NonOwner_GetsSameExceptionTypeAndMessage_AsMissingBooking(Func<BookingService, Guid, Guid, Task> call)
    {
        var missingId = Guid.NewGuid();

        var notOwner = Assert.ThrowsAsync<KeyNotFoundException>(() => call(_service, _booking.BookingId, OtherId))!;
        var missing  = Assert.ThrowsAsync<KeyNotFoundException>(() => call(_service, missingId, OtherId))!;

        Assert.Multiple(() =>
        {
            Assert.That(notOwner.GetType(), Is.EqualTo(missing.GetType()));
            Assert.That(notOwner.Message, Is.EqualTo($"Booking '{_booking.BookingId}' not found."));
            Assert.That(missing.Message,  Is.EqualTo($"Booking '{missingId}' not found."));
            Assert.That(notOwner.Message.Replace(_booking.BookingId.ToString(), "<id>"),
                Is.EqualTo(missing.Message.Replace(missingId.ToString(), "<id>")));
        });
    }

    [TestCaseSource(nameof(AllCalls))]
    public void NonOwner_NeverTriggersASpotCallOrSagaCommand(Func<BookingService, Guid, Guid, Task> call)
    {
        Assert.ThrowsAsync<KeyNotFoundException>(() => call(_service, _booking.BookingId, OtherId));

        _spots.VerifyNoOtherCalls();
        _saga.VerifyNoOtherCalls();
        _repo.Verify(r => r.UpdateAsync(It.IsAny<BookingEntity>(), It.IsAny<CancellationToken>()), Times.Never);
        Assert.That(_booking.Status, Is.EqualTo(BookingStatus.Confirmed));
    }

    [Test]
    public async Task Owner_StillWorks()
    {
        Assert.That((await _service.GetByIdAsync(_booking.BookingId, OwnerId)).BookingId, Is.EqualTo(_booking.BookingId));

        await _service.CancelAsync(_booking.BookingId, OwnerId, "changed my mind");
        _saga.Verify(s => s.SendAsync(It.IsAny<CancelBookingCommand>(), It.IsAny<CancellationToken>()), Times.Once);

        await _service.CheckInAsync(_booking.BookingId, OwnerId);
        _spots.Verify(s => s.OccupyAsync(_booking.SpotId, OwnerId, _booking.BookingId, It.IsAny<CancellationToken>()), Times.Once);
    }

    // ── Check-in has no side effect unless it is allowed ─────────────────────

    [TestCase(BookingStatus.Pending)]
    [TestCase(BookingStatus.CheckedIn)]
    [TestCase(BookingStatus.Completed)]
    [TestCase(BookingStatus.Cancelled)]
    public void CheckIn_InTheWrongStatus_IsRefused_BeforeSpotIsCalled(BookingStatus status)
    {
        var booking = BookingEntity.Create(OwnerId, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            VehicleType.FourWheeler, Now.AddMinutes(10), 20m, Guid.NewGuid().ToString());
        if (status == BookingStatus.Cancelled) booking.Cancel("x");
        if (status is BookingStatus.CheckedIn or BookingStatus.Completed) { booking.Confirm(); booking.CheckIn(); }
        if (status == BookingStatus.Completed) booking.Complete(20m);
        _repo.Setup(r => r.GetByIdAsync(booking.BookingId, It.IsAny<CancellationToken>())).ReturnsAsync(booking);

        Assert.ThrowsAsync<InvalidOperationException>(() => _service.CheckInAsync(booking.BookingId, OwnerId));

        _spots.VerifyNoOtherCalls();
        Assert.That(booking.Status, Is.EqualTo(status));
    }

    [Test]
    public void CheckIn_WhenSpotRefuses_LeavesTheBookingConfirmed()
    {
        _spots.Setup(s => s.OccupyAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
              .ThrowsAsync(new InvalidOperationException("not held"));

        Assert.ThrowsAsync<InvalidOperationException>(() => _service.CheckInAsync(_booking.BookingId, OwnerId));

        Assert.That(_booking.Status, Is.EqualTo(BookingStatus.Confirmed));
        _repo.Verify(r => r.UpdateAsync(It.IsAny<BookingEntity>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    // ── HTTP shape ────────────────────────────────────────────────────────────

    private static async Task<(int Status, string Body)> RunThroughMiddleware(Exception ex)
    {
        var env = new Mock<IWebHostEnvironment>();
        env.SetupGet(e => e.EnvironmentName).Returns("Production");

        var middleware = new ExceptionHandlingMiddleware(
            _ => throw ex, NullLogger<ExceptionHandlingMiddleware>.Instance, env.Object);

        var ctx = new DefaultHttpContext();
        ctx.Response.Body = new MemoryStream();
        await middleware.InvokeAsync(ctx);

        ctx.Response.Body.Position = 0;
        return (ctx.Response.StatusCode, await new StreamReader(ctx.Response.Body).ReadToEndAsync());
    }

    [Test]
    public async Task NonOwner_Returns404_WithTheSameJsonShape_AsNotFound()
    {
        var notOwnerEx = Assert.ThrowsAsync<KeyNotFoundException>(
            () => _service.GetByIdAsync(_booking.BookingId, OtherId))!;
        var missingEx = Assert.ThrowsAsync<KeyNotFoundException>(
            () => _service.GetByIdAsync(Guid.NewGuid(), OtherId))!;

        var notOwner = await RunThroughMiddleware(notOwnerEx);
        var missing  = await RunThroughMiddleware(missingEx);

        Assert.Multiple(() =>
        {
            Assert.That(notOwner.Status, Is.EqualTo(404));
            Assert.That(missing.Status,  Is.EqualTo(404));

            var a = JsonDocument.Parse(notOwner.Body).RootElement;
            var b = JsonDocument.Parse(missing.Body).RootElement;
            Assert.That(a.EnumerateObject().Select(p => p.Name), Is.EqualTo(b.EnumerateObject().Select(p => p.Name)));
            Assert.That(a.GetProperty("success").GetBoolean(), Is.False);
            Assert.That(a.GetProperty("message").GetString(), Is.EqualTo($"Booking '{_booking.BookingId}' not found."));
        });
    }
}
