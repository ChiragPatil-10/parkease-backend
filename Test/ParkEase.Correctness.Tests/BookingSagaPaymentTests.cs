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
/// Prepaid bookings: the saga confirms only when the driver's payment arrives, a timeout cancels an
/// unpaid booking and frees the spot, and a late or repeated payment event is harmless.
/// </summary>
[TestFixture]
public class BookingSagaPaymentTests
{
    private static readonly Guid DriverId = Guid.NewGuid();
    private static readonly Guid LotId    = Guid.NewGuid();
    private static readonly Guid SpotId   = Guid.NewGuid();

    private Mock<ISpotServiceClient> _spots  = null!;
    private Mock<Booking.Application.Interfaces.IEventPublisher> _events = null!;
    private ServiceProvider          _provider = null!;
    private ITestHarness             _harness  = null!;
    private BookingEntity            _booking  = null!;

    private ISagaStateMachineTestHarness<BookingFulfillmentStateMachine, BookingState> Saga =>
        _harness.GetSagaStateMachineHarness<BookingFulfillmentStateMachine, BookingState>();

    [SetUp]
    public async Task SetUp()
    {
        _booking = BookingEntity.Create(DriverId, LotId, SpotId, Guid.NewGuid(), VehicleType.FourWheeler,
            DateTime.UtcNow.AddMinutes(15), 20m, "saga-payment-key");

        _spots = new Mock<ISpotServiceClient>();
        _spots.Setup(s => s.ReserveAsync(SpotId, DriverId, It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync((SpotDto)null!);
        _spots.Setup(s => s.ReleaseAsync(SpotId, DriverId, It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync((SpotDto)null!);

        _events = new Mock<Booking.Application.Interfaces.IEventPublisher>();

        var repo = new Mock<IBookingRepository>();
        repo.Setup(r => r.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(() => _booking);

        _provider = new ServiceCollection()
            .AddLogging()
            .AddScoped(_ => _spots.Object)
            .AddScoped(_ => Mock.Of<ILotServiceClient>())
            .AddScoped(_ => repo.Object)
            .AddScoped(_ => _events.Object)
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

    private async Task StartBooking()
    {
        await _harness.Bus.Publish(new CreateBookingCommand(
            _booking.BookingId, DriverId, LotId, SpotId, Guid.NewGuid(),
            VehicleType.FourWheeler, DateTime.UtcNow, 20m));
        Assert.That(await Saga.Exists(_booking.BookingId, x => x.PaymentPending, TimeSpan.FromSeconds(10)), Is.Not.Null);
    }

    // The saga publishes through its consume context, so these events show up on the harness bus.
    private int PublishedCount<T>() where T : class => _harness.Published.Select<T>().Count();

    private void VerifyPublished<T>(int expected) where T : class
    {
        if (expected > 0)
        {
            var deadline = DateTime.UtcNow.AddSeconds(5);
            while (PublishedCount<T>() < expected && DateTime.UtcNow < deadline)
                Thread.Sleep(25);
        }
        Assert.That(PublishedCount<T>(), Is.EqualTo(expected), typeof(T).Name + " published count");
    }

    private void VerifyConfirmedPublished(int expected) => VerifyPublished<BookingConfirmedEvent>(expected);

    private void VerifyCancelledPublished(int expected) => VerifyPublished<BookingCancelledEvent>(expected);

    private BookingCancelledEvent? PublishedCancelled() =>
        _harness.Published.Select<BookingCancelledEvent>().FirstOrDefault()?.Context.Message;

    // A Pending booking younger than 2 minutes with no saga row is treated as "create may be in flight"
    // (the cancel is retried), so tests for the old-booking path back-date the booking.
    private void AgeBooking() =>
        typeof(BookingEntity).GetProperty(nameof(BookingEntity.CreatedAt))!.SetValue(_booking, DateTime.UtcNow.AddMinutes(-5));

    private async Task WaitUntil(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!condition() && DateTime.UtcNow < deadline)
            await Task.Delay(50);
    }

    // ── Waiting for payment ──────────────────────────────────────────────────

    [Test]
    public async Task AfterTheOrderIsCreated_TheBookingStaysPending_UntilThePaymentArrives()
    {
        await StartBooking();
        await Task.Delay(500);

        Assert.Multiple(() =>
        {
            Assert.That(_booking.Status, Is.EqualTo(BookingStatus.Pending));
            VerifyConfirmedPublished(0);
        });
    }

    [Test]
    public async Task PaymentPaid_ConfirmsTheBooking()
    {
        await StartBooking();

        await _harness.Bus.Publish(new PaymentPaidEvent(_booking.BookingId, "pay_1"));

        Assert.That(await Saga.Exists(_booking.BookingId, x => x.Confirmed, TimeSpan.FromSeconds(10)), Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(_booking.Status, Is.EqualTo(BookingStatus.Confirmed));
            VerifyConfirmedPublished(1);
        });
    }

    [Test]
    public async Task ARepeatedPaymentPaidEvent_IsIgnored_AndDoesNotFaultTheSaga()
    {
        await StartBooking();
        await _harness.Bus.Publish(new PaymentPaidEvent(_booking.BookingId, "pay_1"));
        Assert.That(await Saga.Exists(_booking.BookingId, x => x.Confirmed, TimeSpan.FromSeconds(10)), Is.Not.Null);

        await _harness.Bus.Publish(new PaymentPaidEvent(_booking.BookingId, "pay_1"));
        await Task.Delay(500);

        Assert.Multiple(() =>
        {
            Assert.That(_harness.Published.Select<Fault<PaymentPaidEvent>>().Any(), Is.False);
            Assert.That(_booking.Status, Is.EqualTo(BookingStatus.Confirmed));
            VerifyConfirmedPublished(1);
        });
    }

    // ── Timeout ──────────────────────────────────────────────────────────────

    [Test]
    public async Task TheTimeoutCancel_CancelsTheUnpaidBooking_AndReleasesTheSpot()
    {
        await StartBooking();

        await _harness.Bus.Publish(new CancelBookingCommand(_booking.BookingId, "Payment was not received in time."));

        Assert.That(await Saga.NotExists(_booking.BookingId, TimeSpan.FromSeconds(10)), Is.Null, "saga should finish");
        Assert.Multiple(() =>
        {
            Assert.That(_booking.Status, Is.EqualTo(BookingStatus.Cancelled));
            _spots.Verify(s => s.ReleaseAsync(SpotId, DriverId, It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Once);
            VerifyCancelledPublished(1);
        });
    }

    [Test]
    public async Task APaymentThatArrivesAfterTheTimeout_DoesNotConfirmTheCancelledBooking()
    {
        await StartBooking();
        await _harness.Bus.Publish(new CancelBookingCommand(_booking.BookingId, "Payment was not received in time."));
        Assert.That(await Saga.NotExists(_booking.BookingId, TimeSpan.FromSeconds(10)), Is.Null);

        await _harness.Bus.Publish(new PaymentPaidEvent(_booking.BookingId, "pay_late"));
        await Task.Delay(500);

        Assert.Multiple(() =>
        {
            Assert.That(_booking.Status, Is.EqualTo(BookingStatus.Cancelled));
            VerifyConfirmedPublished(0);
            Assert.That(_harness.Published.Select<Fault<PaymentPaidEvent>>().Any(), Is.False);
        });
    }

    // ── A booking stuck with no saga instance (the create command was lost) ─────

    [Test]
    public async Task CancelWithNoSagaInstance_CancelsAStillPendingBooking()
    {
        AgeBooking();
        await _harness.Bus.Publish(new CancelBookingCommand(_booking.BookingId, "Payment was not received in time."));
        await WaitUntil(() => _booking.Status == BookingStatus.Cancelled);

        Assert.Multiple(() =>
        {
            Assert.That(_booking.Status, Is.EqualTo(BookingStatus.Cancelled));
            VerifyCancelledPublished(1);
            // without a saga we cannot know this booking ever reserved the spot, so the release is the guarded
            // one: it carries the booking id and Spot frees the spot only if this booking holds it
            _spots.Verify(s => s.ReleaseAsync(SpotId, DriverId, _booking.BookingId, It.IsAny<CancellationToken>()),
                Times.Once);
        });
    }

    [TestCase(BookingStatus.Confirmed)]
    [TestCase(BookingStatus.Cancelled)]
    public async Task CancelWithNoSagaInstance_LeavesABookingThatIsNotPendingAlone(BookingStatus status)
    {
        if (status == BookingStatus.Confirmed) _booking.Confirm();
        if (status == BookingStatus.Cancelled) _booking.Cancel("earlier");

        await _harness.Bus.Publish(new CancelBookingCommand(_booking.BookingId, "Payment was not received in time."));
        await Task.Delay(700);

        Assert.That(_booking.Status, Is.EqualTo(status));
        VerifyCancelledPublished(0);
    }

    // ── Cancel reason codes ──────────────────────────────────────────────────

    [Test]
    public async Task CancelCommandWithCode_StoresThatCode()
    {
        await StartBooking();
        await _harness.Bus.Publish(new CancelBookingCommand(
            _booking.BookingId, "Payment was not received in time.", CancellationReason.PaymentTimeout));

        Assert.That(await Saga.NotExists(_booking.BookingId, TimeSpan.FromSeconds(10)), Is.Null);
        Assert.That(_booking.CancelReason, Is.EqualTo(CancellationReason.PaymentTimeout));
    }

    [Test]
    public async Task CancelCommandWithoutCode_StoresOther()
    {
        await StartBooking();
        await _harness.Bus.Publish(new CancelBookingCommand(_booking.BookingId, "old message"));

        Assert.That(await Saga.NotExists(_booking.BookingId, TimeSpan.FromSeconds(10)), Is.Null);
        Assert.That(_booking.CancelReason, Is.EqualTo(CancellationReason.Other));
    }

    [Test]
    public async Task PaymentFailed_StoresPaymentFailed()
    {
        await StartBooking();
        await _harness.Bus.Publish(new PaymentFailedEvent(_booking.BookingId, "order could not be created"));

        Assert.That(await Saga.NotExists(_booking.BookingId, TimeSpan.FromSeconds(10)), Is.Null);
        Assert.Multiple(() =>
        {
            Assert.That(_booking.Status, Is.EqualTo(BookingStatus.Cancelled));
            Assert.That(_booking.CancelReason, Is.EqualTo(CancellationReason.PaymentFailed));
        });
    }

    [Test]
    public async Task SpotReservationFailed_StoresSpotUnavailable()
    {
        _spots.Setup(s => s.ReserveAsync(SpotId, DriverId, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
              .ThrowsAsync(new InvalidOperationException("spot taken"));

        await _harness.Bus.Publish(new CreateBookingCommand(
            _booking.BookingId, DriverId, LotId, SpotId, Guid.NewGuid(),
            VehicleType.FourWheeler, DateTime.UtcNow, 20m));
        await WaitUntil(() => _booking.Status == BookingStatus.Cancelled);

        Assert.That(_booking.CancelReason, Is.EqualTo(CancellationReason.SpotUnavailable));
    }

    [Test]
    public async Task CancelWithNoSagaInstance_UsesTheCommandsCode()
    {
        AgeBooking();
        await _harness.Bus.Publish(new CancelBookingCommand(
            _booking.BookingId, "Payment was not received in time.", CancellationReason.PaymentTimeout));
        await WaitUntil(() => _booking.Status == BookingStatus.Cancelled);

        Assert.That(_booking.CancelReason, Is.EqualTo(CancellationReason.PaymentTimeout));
    }

    // ── The published event carries the entity's code ───────────────────────


    [Test]
    public async Task CancelledEvent_CarriesTheCodeTheEntityStored_AndTheUnchangedFreeText()
    {

        await StartBooking();
        await _harness.Bus.Publish(new CancelBookingCommand(
            _booking.BookingId, "Payment was not received in time.", CancellationReason.PaymentTimeout));
        await WaitUntil(() => PublishedCancelled() is not null);
        var published = PublishedCancelled();

        Assert.Multiple(() =>
        {
            Assert.That(published, Is.Not.Null);
            Assert.That(published!.CancelReasonCode, Is.EqualTo(_booking.CancelReason!.Value.ToString()));
            Assert.That(published.CancelReasonCode, Is.EqualTo("PaymentTimeout"));
            Assert.That(published.CancelReason, Is.EqualTo("Payment was not received in time."));
        });
    }

    [Test]
    public async Task CancelledEvent_FromPaymentFailed_CarriesPaymentFailed()
    {

        await StartBooking();
        await _harness.Bus.Publish(new PaymentFailedEvent(_booking.BookingId, "Razorpay error: BAD_REQUEST"));
        await WaitUntil(() => PublishedCancelled() is not null);
        var published = PublishedCancelled();

        Assert.Multiple(() =>
        {
            Assert.That(published!.CancelReasonCode, Is.EqualTo("PaymentFailed"));
            Assert.That(published.CancelReason, Is.EqualTo("Razorpay error: BAD_REQUEST"));
        });
    }

    [Test]
    public async Task CancelledEvent_WithNoSagaInstanceAndNoCode_CarriesOther()
    {
        AgeBooking();

        await _harness.Bus.Publish(new CancelBookingCommand(_booking.BookingId, "old message"));
        await WaitUntil(() => PublishedCancelled() is not null);
        var published = PublishedCancelled();

        Assert.That(published!.CancelReasonCode, Is.EqualTo("Other"));
    }
}
