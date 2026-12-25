using MassTransit;
using MassTransit.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using ParkEase.Booking.Application.Sagas;
using ParkEase.Booking.Domain.Enums;
using ParkEase.Booking.Domain.Events;
using ParkEase.Payment.Application.Interfaces;
using ParkEase.Payment.Domain.Entities;
using ParkEase.Payment.Domain.Enums;
using ParkEase.Payment.Domain.Events;
using ParkEase.Payment.Infrastructure.Consumers;
using ParkEase.Payment.Infrastructure.Services;

namespace ParkEase.Payment.Tests;

/// <summary>Runs the real consumers on MassTransit's in-memory test harness.</summary>
[TestFixture]
public class PaymentConsumerTests
{
    private static readonly Guid BookingId = Guid.NewGuid();
    private static readonly Guid DriverId  = Guid.NewGuid();

    private FakePaymentRepository _repo      = null!;
    private FakeGateway           _gateway   = null!;
    private RecordingPublisher    _publisher = null!;
    private ServiceProvider       _provider  = null!;
    private ITestHarness          _harness   = null!;

    [SetUp]
    public async Task SetUp()
    {
        _repo      = new FakePaymentRepository();
        _gateway   = new FakeGateway();
        _publisher = new RecordingPublisher();

        _provider = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IPaymentRepository>(_repo)
            .AddSingleton<IPaymentGatewayClient>(_gateway)
            .AddSingleton<IEventPublisher>(_publisher)
            .AddScoped<IPaymentSettlementService, PaymentSettlementService>()
            .AddMassTransitTestHarness(x =>
            {
                x.AddConsumer<BookingCreatedEventConsumer>();
                x.AddConsumer<BookingCancelledEventConsumer>();
                x.AddConsumer<BookingCompletedEventConsumer>();
                x.AddConfigureEndpointsCallback((_, cfg) =>
                    cfg.UseMessageRetry(r => r.Immediate(PaymentRetry.Intervals.Length))); // as in the service, without the waits
            })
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

    private static PaymentEntity Payment(PaymentStatus status, string? razorpayPaymentId = null)
    {
        var p = PaymentEntity.Create(BookingId, DriverId, 20m, "order_abc");
        if (status == PaymentStatus.Created) return p;
        if (status == PaymentStatus.Voided)  { p.MarkVoided(); return p; }
        if (status == PaymentStatus.Held)
        {
            typeof(PaymentEntity).GetProperty(nameof(PaymentEntity.Status))!.SetValue(p, PaymentStatus.Held);
            return p;
        }

        if (razorpayPaymentId is not null) p.MarkPaid(razorpayPaymentId);
        else typeof(PaymentEntity).GetProperty(nameof(PaymentEntity.Status))!.SetValue(p, PaymentStatus.Captured);

        if (status == PaymentStatus.Refunded)     p.MarkRefunded("rfnd_1");
        if (status == PaymentStatus.RefundFailed) p.MarkRefundFailed("earlier failure");
        return p;
    }

    private async Task Cancel() =>
        await _harness.Bus.Publish(new BookingCancelledEvent(BookingId, "test", DateTime.UtcNow));

    private async Task AssertConsumed<T>() where T : class
    {
        Assert.That(await _harness.Consumed.Any<T>(), Is.True, "message was not consumed");
        Assert.That(await _harness.Published.Any<Fault<T>>(), Is.False, "consumer faulted");
    }

    // ── Order created ────────────────────────────────────────────────────────

    [Test]
    public async Task BookingCreated_SavesAPaymentAwaitingPayment_AndConfirmsNothing()
    {
        await _harness.Bus.Publish(new BookingCreatedEvent(
            BookingId, DriverId, Guid.NewGuid(), Guid.NewGuid(), VehicleType.FourWheeler, 20m, DateTime.UtcNow));
        await AssertConsumed<BookingCreatedEvent>();

        var saved = await _repo.GetByBookingIdAsync(BookingId);
        Assert.Multiple(() =>
        {
            Assert.That(saved, Is.Not.Null);
            Assert.That(saved!.Status, Is.EqualTo(PaymentStatus.Created));
            Assert.That(saved.GatewayOrderId, Is.EqualTo("order_test"));
            Assert.That(_publisher.Messages, Is.Empty, "the booking must stay Pending until the driver pays");
        });
    }

    [Test]
    public async Task BookingCreated_WhenTheOrderCannotBeCreated_SavesFailed_AndCancelsTheBooking()
    {
        _gateway.OrderFailure = new PaymentGatewayException("no network");

        await _harness.Bus.Publish(new BookingCreatedEvent(
            BookingId, DriverId, Guid.NewGuid(), Guid.NewGuid(), VehicleType.FourWheeler, 20m, DateTime.UtcNow));
        await AssertConsumed<BookingCreatedEvent>();

        var saved = await _repo.GetByBookingIdAsync(BookingId);
        Assert.Multiple(() =>
        {
            Assert.That(saved!.Status, Is.EqualTo(PaymentStatus.Failed));
            Assert.That(_publisher.Messages.OfType<PaymentFailedEvent>().Single().BookingId, Is.EqualTo(BookingId));
        });
    }

    [Test]
    public async Task BookingCreated_WhenRazorpayIsAwayForAMoment_TriesAgain_AndKeepsTheBooking()
    {
        _gateway.OrderFailure  = new PaymentGatewayException("timeout", isTemporary: true);
        _gateway.OrderFailures = 2;

        await PublishCreated();

        var saved = await _repo.GetByBookingIdAsync(BookingId);
        Assert.Multiple(() =>
        {
            Assert.That(_gateway.OrderCalls, Is.EqualTo(3));
            Assert.That(saved!.Status, Is.EqualTo(PaymentStatus.Created));
            Assert.That(_publisher.Messages, Is.Empty);
        });
    }

    [Test]
    public async Task BookingCreated_WhenRazorpayStaysAway_GivesUpAfterTheLastRetry_AndCancelsOnce()
    {
        _gateway.OrderFailure = new PaymentGatewayException("timeout", isTemporary: true);

        await PublishCreated();

        var saved = await _repo.GetByBookingIdAsync(BookingId);
        Assert.Multiple(() =>
        {
            Assert.That(_gateway.OrderCalls, Is.EqualTo(PaymentRetry.Intervals.Length + 1));
            Assert.That(saved!.Status, Is.EqualTo(PaymentStatus.Failed));
            Assert.That(_publisher.Count<PaymentFailedEvent>(), Is.EqualTo(1));
        });
    }

    [Test]
    public async Task BookingCreated_WhenRazorpayRefuses_IsNotTriedAgain()
    {
        _gateway.OrderFailure = new PaymentGatewayException("HTTP 400");

        await PublishCreated();

        Assert.That(_gateway.OrderCalls, Is.EqualTo(1));
    }

    private async Task PublishCreated()
    {
        await _harness.Bus.Publish(new BookingCreatedEvent(
            BookingId, DriverId, Guid.NewGuid(), Guid.NewGuid(), VehicleType.FourWheeler, 20m, DateTime.UtcNow));
        await AssertConsumed<BookingCreatedEvent>();
    }

    [Test]
    public async Task BookingCreated_WhenTheOrderFails_PublishesAGenericReason_NeverTheExceptionText()
    {
        const string raw = "no network to https://api.razorpay.com key rzp_live_secret";
        _gateway.OrderFailure = new PaymentGatewayException(raw);

        await _harness.Bus.Publish(new BookingCreatedEvent(
            BookingId, DriverId, Guid.NewGuid(), Guid.NewGuid(), VehicleType.FourWheeler, 20m, DateTime.UtcNow));
        await AssertConsumed<BookingCreatedEvent>();

        var published = _publisher.Messages.OfType<PaymentFailedEvent>().Single();
        var saved     = await _repo.GetByBookingIdAsync(BookingId);
        Assert.Multiple(() =>
        {
            Assert.That(published.Reason, Is.EqualTo("Payment could not be set up."));
            Assert.That(published.Reason, Does.Not.Contain("razorpay").IgnoreCase);
            Assert.That(saved!.FailureReason, Is.EqualTo(raw), "support still gets the raw text on the payment");
        });
    }

    // ── Cancellation ─────────────────────────────────────────────────────────

    [Test]
    public async Task Cancel_OfAnUnpaidBooking_VoidsThePayment_WithoutTouchingRazorpay()
    {
        var p = Payment(PaymentStatus.Created);
        _repo.Seed(p);

        await Cancel();
        await AssertConsumed<BookingCancelledEvent>();

        Assert.That(p.Status, Is.EqualTo(PaymentStatus.Voided));
        Assert.That(_gateway.RefundCalls, Is.Zero);
    }

    [Test]
    public async Task Cancel_OfAPaidBooking_RefundsInFull_Once()
    {
        var p = Payment(PaymentStatus.Captured, "pay_1");
        _repo.Seed(p);

        await Cancel();
        await AssertConsumed<BookingCancelledEvent>();

        Assert.Multiple(() =>
        {
            Assert.That(p.Status, Is.EqualTo(PaymentStatus.Refunded));
            Assert.That(p.RefundId, Is.EqualTo("rfnd_test"));
            Assert.That(_gateway.Refunds.Single(), Is.EqualTo(("pay_1", 2000L)));
            Assert.That(_publisher.Count<PaymentRefundedEvent>(), Is.EqualTo(1));
        });

        // A redelivered cancellation must not refund again.
        await Cancel();
        await Task.Delay(500); // let the second delivery be consumed
        Assert.That(_gateway.RefundCalls, Is.EqualTo(1));
    }

    [Test]
    public async Task Cancel_WhenTheRefundFails_IsLogged_FlaggedRefundFailed_AndDoesNotCrashTheConsumer()
    {
        var p = Payment(PaymentStatus.Captured, "pay_1");
        _repo.Seed(p);
        _gateway.RefundFailure = new PaymentGatewayException("razorpay returned 500");

        await Cancel();
        await AssertConsumed<BookingCancelledEvent>();

        Assert.Multiple(() =>
        {
            Assert.That(p.Status, Is.EqualTo(PaymentStatus.RefundFailed));
            Assert.That(p.FailureReason, Does.Contain("razorpay returned 500"));
            Assert.That(_gateway.RefundCalls, Is.EqualTo(1), "no retry loop");
            Assert.That(_publisher.Count<PaymentRefundedEvent>(), Is.Zero);
        });
    }

    [Test]
    public async Task Cancel_OfARefundFailedPayment_IsNotRetriedAutomatically()
    {
        var p = Payment(PaymentStatus.RefundFailed, "pay_1");
        _repo.Seed(p);

        await Cancel();
        await AssertConsumed<BookingCancelledEvent>();

        Assert.That(p.Status, Is.EqualTo(PaymentStatus.RefundFailed));
        Assert.That(_gateway.RefundCalls, Is.Zero);
    }

    [Test]
    public async Task Cancel_OfALegacyHeldPayment_StillVoidsIt()
    {
        var p = Payment(PaymentStatus.Held);
        _repo.Seed(p);

        await Cancel();
        await AssertConsumed<BookingCancelledEvent>();

        Assert.That(p.Status, Is.EqualTo(PaymentStatus.Voided));
    }

    [Test]
    public async Task Cancel_OfALegacyCapturedPayment_IsMarkedRefunded_WithoutACallToRazorpay()
    {
        var p = Payment(PaymentStatus.Captured); // captured in the database only: no Razorpay payment id
        _repo.Seed(p);

        await Cancel();
        await AssertConsumed<BookingCancelledEvent>();

        Assert.That(p.Status, Is.EqualTo(PaymentStatus.Refunded));
        Assert.That(_gateway.RefundCalls, Is.Zero, "there was never a real payment to refund");
    }

    // ── Checkout ─────────────────────────────────────────────────────────────

    [Test]
    public async Task Completed_LeavesAnAlreadyCapturedPayment_Alone()
    {
        var p = Payment(PaymentStatus.Captured, "pay_1");
        _repo.Seed(p);

        await _harness.Bus.Publish(new BookingCompletedEvent(BookingId, DateTime.UtcNow, 20m, DateTime.UtcNow));
        await AssertConsumed<BookingCompletedEvent>();

        Assert.That(p.Status, Is.EqualTo(PaymentStatus.Captured));
        Assert.That(_publisher.Messages, Is.Empty);
    }

    [Test]
    public async Task Completed_StillCapturesALegacyHeldPayment()
    {
        var p = Payment(PaymentStatus.Held);
        _repo.Seed(p);

        await _harness.Bus.Publish(new BookingCompletedEvent(BookingId, DateTime.UtcNow, 20m, DateTime.UtcNow));
        await AssertConsumed<BookingCompletedEvent>();

        Assert.That(p.Status, Is.EqualTo(PaymentStatus.Captured));
        Assert.That(_publisher.Count<PaymentCapturedEvent>(), Is.EqualTo(1));
    }
}
