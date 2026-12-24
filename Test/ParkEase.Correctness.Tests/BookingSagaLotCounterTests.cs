using MassTransit;
using MassTransit.Testing;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using ParkEase.Booking.Application.DTOs;
using ParkEase.Booking.Application.Interfaces;
using ParkEase.Booking.Application.Sagas;
using ParkEase.Booking.Domain.Entities;
using ParkEase.Booking.Domain.Enums;
using ParkEase.Booking.Domain.Interfaces;
using ParkEase.Booking.Infrastructure.Sagas;

namespace ParkEase.Correctness.Tests;

/// <summary>
/// Spot Service already adds the slot back to the lot when a spot is released, so the
/// saga must NOT also call the lot service — that would increment the counter twice.
/// </summary>
[TestFixture]
public class BookingSagaLotCounterTests
{
    private static readonly Guid DriverId = Guid.NewGuid();
    private static readonly Guid LotId    = Guid.NewGuid();
    private static readonly Guid SpotId   = Guid.NewGuid();

    private Mock<ISpotServiceClient> _spots = null!;
    private Mock<ILotServiceClient>  _lots  = null!;
    private ServiceProvider          _provider = null!;
    private ITestHarness             _harness  = null!;
    private BookingEntity            _booking  = null!;

    [SetUp]
    public async Task SetUp()
    {
        _booking = BookingEntity.Create(DriverId, LotId, SpotId, Guid.NewGuid(), VehicleType.FourWheeler,
            DateTime.UtcNow.AddMinutes(15), 20m, "saga-test-key");

        _spots = new Mock<ISpotServiceClient>();
        _spots.Setup(s => s.ReserveAsync(SpotId, DriverId, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
              .ReturnsAsync((SpotDto)null!);
        _spots.Setup(s => s.ReleaseAsync(SpotId, DriverId, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
              .ReturnsAsync((SpotDto)null!);
        _lots = new Mock<ILotServiceClient>();

        var repo = new Mock<IBookingRepository>();
        repo.Setup(r => r.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => _booking);

        _provider = new ServiceCollection()
            .AddLogging()
            .AddScoped(_ => _spots.Object)
            .AddScoped(_ => _lots.Object)
            .AddScoped(_ => repo.Object)
            .AddScoped(_ => Mock.Of<IEventPublisher>())
            .AddMassTransitTestHarness(x =>
                x.AddSagaStateMachine<BookingFulfillmentStateMachine, BookingState>().InMemoryRepository())
            .BuildServiceProvider(true);

        _harness = _provider.GetRequiredService<ITestHarness>();
        await _harness.Start();
    }

    [TearDown]
    public async Task TearDown()
    {
        await _harness.Stop();
        await _provider.DisposeAsync();
    }

    /// <summary>Drives a booking to Confirmed: reserve spot, then the driver's payment arrives.</summary>
    private async Task<ISagaStateMachineTestHarness<BookingFulfillmentStateMachine, BookingState>> ConfirmBooking()
    {
        var saga = _harness.GetSagaStateMachineHarness<BookingFulfillmentStateMachine, BookingState>();

        await _harness.Bus.Publish(new CreateBookingCommand(
            _booking.BookingId, DriverId, LotId, SpotId, Guid.NewGuid(),
            VehicleType.FourWheeler, DateTime.UtcNow, 20m));
        Assert.That(await saga.Exists(_booking.BookingId, x => x.PaymentPending, TimeSpan.FromSeconds(10)), Is.Not.Null);

        await _harness.Bus.Publish(new PaymentPaidEvent(_booking.BookingId, "pay_test"));
        Assert.That(await saga.Exists(_booking.BookingId, x => x.Confirmed, TimeSpan.FromSeconds(10)), Is.Not.Null);

        return saga;
    }

    [Test]
    public async Task Cancel_ReleasesTheSpotOnce_AndDoesNotTouchTheLotCounter()
    {
        var saga = await ConfirmBooking();

        await _harness.Bus.Publish(new CancelBookingCommand(_booking.BookingId, "changed my mind"));
        Assert.That(await saga.NotExists(_booking.BookingId, TimeSpan.FromSeconds(10)), Is.Null,
            "saga should finish");

        _spots.Verify(s => s.ReleaseAsync(SpotId, DriverId, It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Once);
        _lots.Verify(l => l.IncrementAvailableAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
        _lots.Verify(l => l.DecrementAvailableAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public async Task Checkout_ReleasesTheSpotOnce_AndDoesNotTouchTheLotCounter()
    {
        var saga = await ConfirmBooking();
        _booking.CheckIn(); // BookingService.CheckInAsync does this before checkout is requested

        await _harness.Bus.Publish(new CheckOutBookingCommand(_booking.BookingId, 20m));
        Assert.That(await saga.NotExists(_booking.BookingId, TimeSpan.FromSeconds(10)), Is.Null,
            "saga should finish");

        _spots.Verify(s => s.ReleaseAsync(SpotId, DriverId, It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Once);
        _lots.Verify(l => l.IncrementAvailableAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public async Task PaymentFailed_ReleasesTheSpotOnce_AndDoesNotTouchTheLotCounter()
    {
        var saga = _harness.GetSagaStateMachineHarness<BookingFulfillmentStateMachine, BookingState>();
        await _harness.Bus.Publish(new CreateBookingCommand(
            _booking.BookingId, DriverId, LotId, SpotId, Guid.NewGuid(),
            VehicleType.FourWheeler, DateTime.UtcNow, 20m));
        Assert.That(await saga.Exists(_booking.BookingId, x => x.PaymentPending, TimeSpan.FromSeconds(10)), Is.Not.Null);

        await _harness.Bus.Publish(new PaymentFailedEvent(_booking.BookingId, "card declined"));
        Assert.That(await saga.NotExists(_booking.BookingId, TimeSpan.FromSeconds(10)), Is.Null,
            "saga should finish");

        _spots.Verify(s => s.ReleaseAsync(SpotId, DriverId, It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Once);
        _lots.Verify(l => l.IncrementAvailableAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
