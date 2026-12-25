using MassTransit;
using MassTransit.Testing;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using ParkEase.Booking.Application.DTOs;
using ParkEase.Booking.Application.Interfaces;
using ParkEase.Booking.Application.Sagas;
using ParkEase.Booking.Domain.Entities;
using ParkEase.Booking.Domain.Enums;
using ParkEase.Booking.Domain.Events;
using ParkEase.Booking.Domain.Interfaces;
using ParkEase.Booking.Infrastructure.Sagas;

namespace ParkEase.Correctness.Tests;

/// <summary>
/// The saga endpoint settings (one message at a time, retry, outbox) plus the races from the live test:
/// a cancel right after create, SpotReserved for a booking that is no longer Pending, and saga events
/// that find no saga row.
/// </summary>
[TestFixture]
public class BookingSagaRaceTests
{
    private sealed class WithoutDatabase : BookingSagaDefinition
    {
        protected override void UseOutbox(IReceiveEndpointConfigurator endpoint, IRegistrationContext context)
            => endpoint.UseInMemoryOutbox(context);
    }

    private static readonly Guid DriverId = Guid.NewGuid();
    private static readonly Guid LotId    = Guid.NewGuid();
    private static readonly Guid SpotId   = Guid.NewGuid();

    private Mock<ISpotServiceClient> _spots = null!;
    private ServiceProvider          _provider = null!;
    private ITestHarness             _harness  = null!;
    private BookingEntity            _booking  = null!;
    private TimeSpan                 _reserveDelay = TimeSpan.Zero;

    private ISagaStateMachineTestHarness<BookingFulfillmentStateMachine, BookingState> Saga =>
        _harness.GetSagaStateMachineHarness<BookingFulfillmentStateMachine, BookingState>();

    [SetUp]
    public async Task SetUp()
    {
        _reserveDelay = TimeSpan.Zero;
        _booking = BookingEntity.Create(DriverId, LotId, SpotId, Guid.NewGuid(), VehicleType.FourWheeler,
            DateTime.UtcNow.AddMinutes(15), 20m, "saga-race-key");

        _spots = new Mock<ISpotServiceClient>();
        _spots.Setup(s => s.ReserveAsync(SpotId, DriverId, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
              .Returns(async () => { await Task.Delay(_reserveDelay); return (SpotDto)null!; });
        _spots.Setup(s => s.ReleaseAsync(SpotId, DriverId, It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync((SpotDto)null!);

        var repo = new Mock<IBookingRepository>();
        repo.Setup(r => r.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(() => _booking);

        _provider = new ServiceCollection()
            .AddLogging()
            .AddScoped(_ => _spots.Object)
            .AddScoped(_ => Mock.Of<ILotServiceClient>())
            .AddScoped(_ => repo.Object)
            .AddMassTransitTestHarness(x =>
                x.AddSagaStateMachine<BookingFulfillmentStateMachine, BookingState, WithoutDatabase>()
                 .InMemoryRepository())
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

    private CreateBookingCommand Create() => new(
        _booking.BookingId, DriverId, LotId, SpotId, Guid.NewGuid(), VehicleType.FourWheeler, DateTime.UtcNow, 20m);

    private int Published<T>() where T : class => _harness.Published.Select<T>().Count();

    private static async Task WaitUntil(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!condition() && DateTime.UtcNow < deadline)
            await Task.Delay(25);
    }

    [Test]
    public async Task CancelRightAfterCreate_ReleasesTheSpot_NoBookingCreated_SagaFinalized()
    {
        _reserveDelay = TimeSpan.FromMilliseconds(400); // the cancel arrives while the spot is being reserved

        await _harness.Bus.Publish(Create());
        await _harness.Bus.Publish(new CancelBookingCommand(_booking.BookingId, "changed my mind", CancellationReason.DriverCancelled));

        await WaitUntil(() => _booking.Status == BookingStatus.Cancelled);
        Assert.That(await Saga.NotExists(_booking.BookingId, TimeSpan.FromSeconds(10)), Is.Null, "saga should finish");
        await Task.Delay(500);

        Assert.Multiple(() =>
        {
            Assert.That(_booking.Status, Is.EqualTo(BookingStatus.Cancelled));
            // The cancel handler releases once. The SpotReserved that then arrives finds no saga row (the saga
            // finished) and the booking is Cancelled, so it sends one more guarded release as a safety net.
            // Release is idempotent and guarded by the booking id, so that second call is a harmless no-op.
            _spots.Verify(s => s.ReleaseAsync(SpotId, DriverId, _booking.BookingId, It.IsAny<CancellationToken>()),
                Times.Between(1, 2, Moq.Range.Inclusive));
            Assert.That(Published<BookingCreatedEvent>(), Is.EqualTo(0));
            Assert.That(Published<BookingCancelledEvent>(), Is.EqualTo(1));
            Assert.That(_harness.Published.Select<Fault<SpotReservedEvent>>().Any(), Is.False);
        });
    }

    [Test]
    public async Task SpotReservedForAnAlreadyCancelledBooking_ReleasesTheSpot_NoBookingCreated()
    {
        _booking.Cancel("cancelled elsewhere", CancellationReason.DriverCancelled);

        await _harness.Bus.Publish(Create());

        await WaitUntil(() => Published<SpotReservedEvent>() > 0);
        Assert.That(await Saga.NotExists(_booking.BookingId, TimeSpan.FromSeconds(10)), Is.Null, "saga should finish");
        await Task.Delay(300);

        Assert.Multiple(() =>
        {
            _spots.Verify(s => s.ReleaseAsync(SpotId, DriverId, It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Once);
            Assert.That(Published<BookingCreatedEvent>(), Is.EqualTo(0));
            Assert.That(_booking.Status, Is.EqualTo(BookingStatus.Cancelled));
        });
    }

    [Test]
    public async Task SpotReservedAndSpotReservationFailed_WithNoSagaInstance_AreDiscarded_NoFault_NoRelease_WhileTheBookingIsLive()
    {
        // The booking is still Pending (live). A missing saga row alone is not proof that it should not hold
        // its spot, so the safety-net release is skipped for a live booking.
        await _harness.Bus.Publish(new SpotReservedEvent(_booking.BookingId, SpotId, LotId));
        await _harness.Bus.Publish(new SpotReservationFailedEvent(_booking.BookingId, "gone"));
        await Task.Delay(800);

        Assert.Multiple(() =>
        {
            Assert.That(_harness.Published.Select<Fault<SpotReservedEvent>>().Any(), Is.False);
            Assert.That(_harness.Published.Select<Fault<SpotReservationFailedEvent>>().Any(), Is.False);
            _spots.Verify(s => s.ReleaseAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
            Assert.That(Published<BookingCreatedEvent>(), Is.EqualTo(0));
        });
    }

    [Test]
    public async Task ASpotReleaseThatFails_NeverFaultsTheSaga()
    {
        _spots.Setup(s => s.ReleaseAsync(SpotId, DriverId, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
              .ThrowsAsync(new InvalidOperationException("Spot is already available."));

        await _harness.Bus.Publish(Create());
        Assert.That(await Saga.Exists(_booking.BookingId, x => x.PaymentPending, TimeSpan.FromSeconds(10)), Is.Not.Null);
        await _harness.Bus.Publish(new CancelBookingCommand(_booking.BookingId, "x", CancellationReason.DriverCancelled));

        Assert.That(await Saga.NotExists(_booking.BookingId, TimeSpan.FromSeconds(10)), Is.Null);
        Assert.That(_booking.Status, Is.EqualTo(BookingStatus.Cancelled));
    }

    [Test]
    public async Task NormalPath_CreateToCompleted_StillWorks()
    {
        await _harness.Bus.Publish(Create());
        Assert.That(await Saga.Exists(_booking.BookingId, x => x.PaymentPending, TimeSpan.FromSeconds(10)), Is.Not.Null);
        await WaitUntil(() => Published<BookingCreatedEvent>() > 0);
        Assert.That(Published<BookingCreatedEvent>(), Is.EqualTo(1));

        await _harness.Bus.Publish(new PaymentPaidEvent(_booking.BookingId, "pay_1"));
        Assert.That(await Saga.Exists(_booking.BookingId, x => x.Confirmed, TimeSpan.FromSeconds(10)), Is.Not.Null);
        Assert.That(_booking.Status, Is.EqualTo(BookingStatus.Confirmed));

        _booking.CheckIn();
        await _harness.Bus.Publish(new CheckOutBookingCommand(_booking.BookingId, 22m));

        Assert.That(await Saga.NotExists(_booking.BookingId, TimeSpan.FromSeconds(10)), Is.Null);
        await WaitUntil(() => Published<BookingCompletedEvent>() > 0);
        Assert.Multiple(() =>
        {
            Assert.That(_booking.Status, Is.EqualTo(BookingStatus.Completed));
            Assert.That(Published<BookingConfirmedEvent>(), Is.EqualTo(1));
            Assert.That(Published<BookingCompletedEvent>(), Is.EqualTo(1));
            _spots.Verify(s => s.ReleaseAsync(SpotId, DriverId, It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Once);
        });
    }

    [Test]
    public async Task CancelledEvent_CarriesDriverLotSpotAndAmount()
    {
        _booking = BookingEntity.Create(DriverId, LotId, SpotId, Guid.NewGuid(), VehicleType.FourWheeler,
            DateTime.UtcNow.AddMinutes(15), 20m, "saga-race-key-2", "Central Plaza", "A-02");

        await _harness.Bus.Publish(Create());
        Assert.That(await Saga.Exists(_booking.BookingId, x => x.PaymentPending, TimeSpan.FromSeconds(10)), Is.Not.Null);
        await _harness.Bus.Publish(new CancelBookingCommand(_booking.BookingId, "x", CancellationReason.DriverCancelled));
        await WaitUntil(() => Published<BookingCancelledEvent>() > 0);

        var msg = _harness.Published.Select<BookingCancelledEvent>().First().Context.Message;
        Assert.Multiple(() =>
        {
            Assert.That(msg.DriverId, Is.EqualTo(DriverId));
            Assert.That(msg.LotName, Is.EqualTo("Central Plaza"));
            Assert.That(msg.SpotNumber, Is.EqualTo("A-02"));
            Assert.That(msg.TotalAmount, Is.EqualTo(20m));
        });
    }
}
