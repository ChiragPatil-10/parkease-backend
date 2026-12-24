using Microsoft.Extensions.Logging.Abstractions;
using ParkEase.Booking.Application.Sagas;
using ParkEase.Payment.Application.DTOs;
using ParkEase.Payment.Application.Interfaces;
using ParkEase.Payment.Application.Services;
using ParkEase.Payment.Domain.Entities;
using ParkEase.Payment.Domain.Enums;
using ParkEase.Payment.Domain.Events;
using ParkEase.Payment.Infrastructure.Services;

namespace ParkEase.Payment.Tests;

[TestFixture]
public class PaymentVerifyTests
{
    private const string OrderId   = "order_abc";
    private const string PaymentId = "pay_123";

    private static readonly Guid BookingId = Guid.NewGuid();
    private static readonly Guid DriverId  = Guid.NewGuid();

    private FakePaymentRepository _repo      = null!;
    private FakeGateway           _gateway   = null!;
    private RecordingPublisher    _publisher = null!;
    private PaymentService        _service   = null!;
    private PaymentEntity         _payment   = null!;

    [SetUp]
    public void SetUp()
    {
        _repo      = new FakePaymentRepository();
        _gateway   = new FakeGateway();
        _publisher = new RecordingPublisher();

        _payment = PaymentEntity.Create(BookingId, DriverId, 20m, OrderId);
        _repo.Seed(_payment);

        _gateway.PaymentToReturn = Captured();

        var settlement = new PaymentSettlementService(
            _repo, _gateway, _publisher, NullLogger<PaymentSettlementService>.Instance);
        _service = new PaymentService(_repo, _gateway, settlement, Secrets.Options(), new FakeManagers());
    }

    private static GatewayPayment Captured(string status = "captured", long paise = 2000, string currency = "INR",
        string orderId = OrderId, string paymentId = PaymentId) =>
        new(paymentId, orderId, status, paise, currency);

    private static VerifyPaymentRequest Request(
        string orderId = OrderId, string paymentId = PaymentId, string? signature = null, Guid? bookingId = null) =>
        new()
        {
            BookingId         = bookingId ?? BookingId,
            RazorpayOrderId   = orderId,
            RazorpayPaymentId = paymentId,
            RazorpaySignature = signature ?? Secrets.CheckoutSignature(orderId, paymentId)
        };

    private void AssertUnchanged()
    {
        Assert.Multiple(() =>
        {
            Assert.That(_payment.Status, Is.EqualTo(PaymentStatus.Created));
            Assert.That(_payment.RazorpayPaymentId, Is.Null);
            Assert.That(_publisher.Messages, Is.Empty);
        });
    }

    [Test]
    public async Task ValidSignature_CapturesThePayment_AndTellsTheSagaToConfirm()
    {
        var response = await _service.VerifyAsync(Request(), DriverId);

        Assert.Multiple(() =>
        {
            Assert.That(response.Status, Is.EqualTo("Captured"));
            Assert.That(response.RazorpayPaymentId, Is.EqualTo(PaymentId));
            Assert.That(response.PaidAt, Is.Not.Null);
            Assert.That(response.RazorpayKeyId, Is.EqualTo(Secrets.KeyId));
            Assert.That(response.AmountInPaise, Is.EqualTo(2000));
            Assert.That(response.Currency, Is.EqualTo("INR"));
            Assert.That(_publisher.Messages.OfType<PaymentPaidEvent>().Single(),
                Is.EqualTo(new PaymentPaidEvent(BookingId, PaymentId)));
            Assert.That(_publisher.Count<PaymentCapturedEvent>(), Is.EqualTo(1));
        });
    }

    [Test]
    public void InvalidSignature_IsRejected_AndNothingChanges()
    {
        var ex = Assert.ThrowsAsync<ArgumentException>(
            () => _service.VerifyAsync(Request(signature: "00" + Secrets.CheckoutSignature(OrderId, PaymentId)[2..]), DriverId))!;

        Assert.That(ex.Message, Is.EqualTo("Invalid payment signature."));
        Assert.That(_gateway.FetchCalls, Is.Zero, "must not even ask Razorpay");
        AssertUnchanged();
    }

    [Test]
    public void SignatureMadeWithAnotherPaymentId_IsRejected()
    {
        var forged = Secrets.CheckoutSignature(OrderId, "pay_other");

        Assert.ThrowsAsync<ArgumentException>(() => _service.VerifyAsync(Request(signature: forged), DriverId));
        AssertUnchanged();
    }

    [Test]
    public void OrderThatDoesNotBelongToTheBooking_IsRejected()
    {
        var ex = Assert.ThrowsAsync<ArgumentException>(
            () => _service.VerifyAsync(Request(orderId: "order_someone_else"), DriverId))!;

        Assert.That(ex.Message, Is.EqualTo("The order does not belong to this booking."));
        AssertUnchanged();
    }

    [Test]
    public void SomeoneElsesBooking_IsForbidden_AndNothingChanges()
    {
        Assert.ThrowsAsync<UnauthorizedAccessException>(() => _service.VerifyAsync(Request(), Guid.NewGuid()));

        Assert.That(_gateway.FetchCalls, Is.Zero);
        AssertUnchanged();
    }

    [Test]
    public void UnknownBooking_IsNotFound() =>
        Assert.ThrowsAsync<KeyNotFoundException>(
            () => _service.VerifyAsync(Request(bookingId: Guid.NewGuid()), DriverId));

    [Test]
    public async Task ReplayOfTheSameCall_IsSafe_AndDoesNotCallRazorpayAgain()
    {
        await _service.VerifyAsync(Request(), DriverId);
        var second = await _service.VerifyAsync(Request(), DriverId);

        Assert.Multiple(() =>
        {
            Assert.That(second.Status, Is.EqualTo("Captured"));
            Assert.That(_gateway.FetchCalls, Is.EqualTo(1));
            Assert.That(_publisher.Count<PaymentCapturedEvent>(), Is.EqualTo(1), "captured once");
            Assert.That(_gateway.RefundCalls, Is.Zero);
        });
    }

    [Test]
    public async Task AnotherPaymentForAnAlreadyPaidBooking_IsRejected()
    {
        await _service.VerifyAsync(Request(), DriverId);
        _gateway.PaymentToReturn = Captured(paymentId: "pay_second");

        Assert.ThrowsAsync<InvalidOperationException>(
            () => _service.VerifyAsync(Request(paymentId: "pay_second"), DriverId));
        Assert.That(_payment.RazorpayPaymentId, Is.EqualTo(PaymentId));
    }

    [Test]
    public void RazorpayFetchFailing_ChangesNothing_AndSurfacesAsAGatewayError()
    {
        _gateway.FetchFailure = new PaymentGatewayException("down");

        Assert.ThrowsAsync<PaymentGatewayException>(() => _service.VerifyAsync(Request(), DriverId));
        AssertUnchanged();
    }

    [Test]
    public void PaymentNotYetCaptured_IsNotConfirmed()
    {
        _gateway.PaymentToReturn = Captured(status: "authorized");

        var ex = Assert.ThrowsAsync<InvalidOperationException>(() => _service.VerifyAsync(Request(), DriverId))!;

        Assert.That(ex.Message, Does.Contain("not been captured"));
        AssertUnchanged();
    }

    [TestCase(1999L, "INR")]
    [TestCase(2000L, "USD")]
    public void WrongAmountOrCurrency_IsNotConfirmed(long paise, string currency)
    {
        _gateway.PaymentToReturn = Captured(paise: paise, currency: currency);

        Assert.ThrowsAsync<InvalidOperationException>(() => _service.VerifyAsync(Request(), DriverId));
        AssertUnchanged();
    }

    [Test]
    public void RazorpayPaymentForADifferentOrder_IsNotConfirmed()
    {
        _gateway.PaymentToReturn = Captured(orderId: "order_other");

        Assert.ThrowsAsync<InvalidOperationException>(() => _service.VerifyAsync(Request(), DriverId));
        AssertUnchanged();
    }

    // ── A payment that arrives after the booking was cancelled / timed out ─────

    [Test]
    public void PaymentAfterCancellation_IsRefunded_AndTheBookingIsNotConfirmed()
    {
        _payment.MarkVoided();

        var ex = Assert.ThrowsAsync<InvalidOperationException>(() => _service.VerifyAsync(Request(), DriverId))!;

        Assert.Multiple(() =>
        {
            Assert.That(ex.Message, Does.Contain("refunded"));
            Assert.That(_payment.Status, Is.EqualTo(PaymentStatus.Refunded));
            Assert.That(_payment.RefundId, Is.EqualTo("rfnd_test"));
            Assert.That(_gateway.Refunds.Single(), Is.EqualTo((PaymentId, 2000L)));
            Assert.That(_publisher.Count<PaymentPaidEvent>(), Is.Zero, "the booking must not be confirmed");
            Assert.That(_publisher.Count<PaymentRefundedEvent>(), Is.EqualTo(1));
        });

        // Calling again does not refund twice.
        Assert.ThrowsAsync<InvalidOperationException>(() => _service.VerifyAsync(Request(), DriverId));
        Assert.That(_gateway.RefundCalls, Is.EqualTo(1));
    }

    [Test]
    public void PaymentAfterCancellation_WhenTheRefundFails_IsFlaggedForAManualRefund_WithoutCrashing()
    {
        _payment.MarkVoided();
        _gateway.RefundFailure = new PaymentGatewayException("razorpay down");

        var ex = Assert.ThrowsAsync<InvalidOperationException>(() => _service.VerifyAsync(Request(), DriverId))!;

        Assert.Multiple(() =>
        {
            Assert.That(ex.Message, Does.Contain("manually"));
            Assert.That(_payment.Status, Is.EqualTo(PaymentStatus.RefundFailed));
            Assert.That(_payment.FailureReason, Does.Contain("razorpay down"));
            Assert.That(_payment.RazorpayPaymentId, Is.EqualTo(PaymentId));
            Assert.That(_publisher.Count<PaymentPaidEvent>(), Is.Zero);
        });
    }

    [Test]
    public void FailedPayment_HasNoOrder_SoItCannotBePaid()
    {
        var failed = PaymentEntity.CreateFailed(Guid.NewGuid(), DriverId, 20m, "order failed");
        _repo.Seed(failed);

        Assert.ThrowsAsync<ArgumentException>(
            () => _service.VerifyAsync(Request(bookingId: failed.BookingId), DriverId));
        Assert.That(failed.Status, Is.EqualTo(PaymentStatus.Failed));
    }
}
