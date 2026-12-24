using AutoMapper;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using ParkEase.Booking.Application.Interfaces;
using ParkEase.Booking.Application.Mappings;
using ParkEase.Booking.Application.Sagas;
using ParkEase.Booking.Application.Services;
using ParkEase.Booking.Application.Validators;
using ParkEase.Booking.Domain.Entities;
using ParkEase.Booking.Domain.Enums;
using ParkEase.Booking.Domain.Interfaces;
using ParkEase.Booking.Infrastructure.Background;

namespace ParkEase.Booking.Tests;

/// <summary>Cancel rules once a booking is prepaid, the paymentDueAt field, and the unpaid-booking sweeper.</summary>
[TestFixture]
public class PaymentTimeoutAndCancelTests
{
    private static readonly DateTime Now      = new(2026, 10, 27, 12, 0, 0, DateTimeKind.Utc);
    private static readonly Guid     DriverId = Guid.NewGuid();

    private Mock<IBookingRepository> _repo = null!;
    private Mock<ISagaTrigger>       _saga = null!;
    private BookingService           _service = null!;

    [SetUp]
    public void SetUp()
    {
        _repo = new Mock<IBookingRepository>();
        _saga = new Mock<ISagaTrigger>();

        var mapper = new MapperConfiguration(
            cfg => cfg.AddProfile<BookingProfile>(), NullLoggerFactory.Instance).CreateMapper();

        _service = new BookingService(
            _repo.Object, Mock.Of<ISpotServiceClient>(), Mock.Of<IVehicleServiceClient>(), Mock.Of<ILotServiceClient>(), _saga.Object,
            Mock.Of<IDistributedCache>(), mapper, NullLogger<BookingService>.Instance,
            new BookingCreationValidator(new BookingRulesOptions(), new FixedClock(Now)),
            new BookingRulesOptions());
    }

    private static BookingEntity Booking(BookingStatus status, DateTime? createdAt = null)
    {
        var b = BookingEntity.Create(DriverId, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            VehicleType.FourWheeler, Now.AddMinutes(10), 20m, Guid.NewGuid().ToString());

        if (status is BookingStatus.Confirmed or BookingStatus.CheckedIn) b.Confirm();
        if (status == BookingStatus.CheckedIn) b.CheckIn();
        if (createdAt is not null)
            typeof(BookingEntity).GetProperty(nameof(BookingEntity.CreatedAt))!.SetValue(b, createdAt.Value);
        return b;
    }

    private void Returns(BookingEntity b) =>
        _repo.Setup(r => r.GetByIdAsync(b.BookingId, It.IsAny<CancellationToken>())).ReturnsAsync(b);

    // ── Cancel ───────────────────────────────────────────────────────────────

    [TestCase(BookingStatus.Pending)]
    [TestCase(BookingStatus.Confirmed)]
    public async Task Cancel_BeforeCheckIn_IsAllowed(BookingStatus status)
    {
        var b = Booking(status);
        Returns(b);

        await _service.CancelAsync(b.BookingId, DriverId, "changed my mind");

        _saga.Verify(s => s.SendAsync(
            It.Is<CancelBookingCommand>(c => c.BookingId == b.BookingId && c.Code == CancellationReason.DriverCancelled), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public void Cancel_AfterThePaidTime_IsRefused_SoANoShowIsNotRefunded()
    {
        var b = BookingEntity.Create(DriverId, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            VehicleType.FourWheeler, DateTime.UtcNow.AddHours(-3), 20m, "k-ended", hours: 2);
        b.Confirm();
        Returns(b);

        Assert.ThrowsAsync<InvalidOperationException>(() => _service.CancelAsync(b.BookingId, DriverId, "late"));
        _saga.VerifyNoOtherCalls();
    }

    [TestCase(null, "Cancelled by the driver.")]
    [TestCase("  ", "Cancelled by the driver.")]
    [TestCase(" Plans changed ", "Plans changed")]
    public async Task Cancel_TheReasonIsOptional_AndNeverReachesTheSagaEmpty(string? reason, string sent)
    {
        var b = Booking(BookingStatus.Pending);
        Returns(b);

        await _service.CancelAsync(b.BookingId, DriverId, reason);

        _saga.Verify(s => s.SendAsync(
            It.Is<CancelBookingCommand>(c => c.Reason == sent), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public void Cancel_AfterCheckIn_Returns409Message_AndSendsNothing()
    {
        var b = Booking(BookingStatus.CheckedIn);
        Returns(b);

        var ex = Assert.ThrowsAsync<InvalidOperationException>(
            () => _service.CancelAsync(b.BookingId, DriverId, "leaving"))!;

        Assert.That(ex.Message, Is.EqualTo("Cannot cancel after check-in."));
        _saga.Verify(s => s.SendAsync(It.IsAny<CancelBookingCommand>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    // ── paymentDueAt ─────────────────────────────────────────────────────────

    [Test]
    public async Task PendingBooking_ReportsWhenItWillBeCancelledIfUnpaid()
    {
        var b = Booking(BookingStatus.Pending);
        Returns(b);

        var response = await _service.GetByIdAsync(b.BookingId, DriverId);

        Assert.Multiple(() =>
        {
            Assert.That(response.Status, Is.EqualTo("Pending"));
            Assert.That(response.PaymentDueAt, Is.EqualTo(b.CreatedAt.AddMinutes(15)));
            Assert.That(response.PaymentDueAt!.Value.Kind, Is.EqualTo(DateTimeKind.Utc));
        });
    }

    [Test]
    public async Task ConfirmedBooking_HasNoPaymentDueAt()
    {
        var b = Booking(BookingStatus.Confirmed);
        Returns(b);

        Assert.That((await _service.GetByIdAsync(b.BookingId, DriverId)).PaymentDueAt, Is.Null);
    }

    // ── Sweeper ──────────────────────────────────────────────────────────────

    private PendingBookingSweeper Sweeper(BookingRulesOptions? rules = null)
    {
        var scopes = new ServiceCollection()
            .AddScoped(_ => _repo.Object)
            .AddScoped(_ => _saga.Object)
            .BuildServiceProvider();

        return new PendingBookingSweeper(
            scopes.GetRequiredService<IServiceScopeFactory>(),
            rules ?? new BookingRulesOptions(),
            new FixedClock(Now),
            NullLogger<PendingBookingSweeper>.Instance);
    }

    [Test]
    public async Task Sweep_CancelsEveryUnpaidBookingOlderThanTheTimeout()
    {
        var stale1 = Booking(BookingStatus.Pending, Now.AddMinutes(-16));
        var stale2 = Booking(BookingStatus.Pending, Now.AddHours(-3));
        DateTime? cutoff = null;
        _repo.Setup(r => r.GetPendingCreatedBeforeAsync(It.IsAny<DateTime>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
             .Callback<DateTime, int, CancellationToken>((c, _, _) => cutoff = c)
             .ReturnsAsync(new List<BookingEntity> { stale2, stale1 });

        var count = await Sweeper().SweepOnceAsync();

        Assert.Multiple(() =>
        {
            Assert.That(count, Is.EqualTo(2));
            Assert.That(cutoff, Is.EqualTo(Now.AddMinutes(-15)), "cutoff = now minus the configured timeout");
        });
        foreach (var b in new[] { stale1, stale2 })
            _saga.Verify(s => s.SendAsync(
                It.Is<CancelBookingCommand>(c => c.BookingId == b.BookingId && c.Reason == "Payment was not received in time." && c.Code == CancellationReason.PaymentTimeout),
                It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task Sweep_WithNothingStale_SendsNothing()
    {
        _repo.Setup(r => r.GetPendingCreatedBeforeAsync(It.IsAny<DateTime>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
             .ReturnsAsync(new List<BookingEntity>());

        Assert.That(await Sweeper().SweepOnceAsync(), Is.Zero);
        _saga.Verify(s => s.SendAsync(It.IsAny<CancelBookingCommand>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public async Task Sweep_UsesTheConfiguredTimeout()
    {
        DateTime? cutoff = null;
        _repo.Setup(r => r.GetPendingCreatedBeforeAsync(It.IsAny<DateTime>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
             .Callback<DateTime, int, CancellationToken>((c, _, _) => cutoff = c)
             .ReturnsAsync(new List<BookingEntity>());

        await Sweeper(new BookingRulesOptions { PaymentTimeoutMinutes = 5 }).SweepOnceAsync();

        Assert.That(cutoff, Is.EqualTo(Now.AddMinutes(-5)));
    }

    [Test]
    public async Task Sweeper_WithATimeoutOfZero_DoesNothing()
    {
        var sweeper = Sweeper(new BookingRulesOptions { PaymentTimeoutMinutes = 0 });

        await sweeper.StartAsync(CancellationToken.None);
        await sweeper.StopAsync(CancellationToken.None);

        _repo.Verify(r => r.GetPendingCreatedBeforeAsync(
            It.IsAny<DateTime>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
