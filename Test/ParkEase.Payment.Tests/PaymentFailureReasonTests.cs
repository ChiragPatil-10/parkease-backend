using Microsoft.Extensions.Logging.Abstractions;
using ParkEase.Payment.Application.Services;
using ParkEase.Payment.Domain.Entities;
using ParkEase.Payment.Infrastructure.Services;

namespace ParkEase.Payment.Tests;

/// <summary>A driver only ever sees a fixed, generic failureReason; Managers/Admins still see the raw text.</summary>
[TestFixture]
public class PaymentFailureReasonTests
{
    private const string RawOrderError  = "Razorpay 500: BAD_REQUEST_ERROR key rzp_live_secret order failed";
    private const string RawRefundError = "Refund call timed out at https://api.razorpay.com/v1/payments/pay_1/refund";

    private static readonly Guid DriverId = Guid.NewGuid();

    private FakePaymentRepository _repo    = null!;
    private PaymentService        _service = null!;

    [SetUp]
    public void SetUp()
    {
        _repo = new FakePaymentRepository();
        var gateway   = new FakeGateway();
        var settlement = new PaymentSettlementService(
            _repo, gateway, new RecordingPublisher(), NullLogger<PaymentSettlementService>.Instance);
        _service = new PaymentService(_repo, gateway, settlement, Secrets.Options(), new FakeManagers());
    }

    private PaymentEntity SeedFailed()
    {
        var p = PaymentEntity.CreateFailed(Guid.NewGuid(), DriverId, 20m, RawOrderError);
        _repo.Seed(p);
        return p;
    }

    private PaymentEntity SeedRefundFailed()
    {
        var p = PaymentEntity.Create(Guid.NewGuid(), DriverId, 20m, "order_1");
        p.MarkPaid("pay_1");
        p.MarkRefundFailed(RawRefundError);
        _repo.Seed(p);
        return p;
    }

    [Test]
    public async Task Driver_FailedPayment_GetsGenericMessage_NeverRawText()
    {
        var p = SeedFailed();

        var r = await _service.GetByBookingIdAsync(p.BookingId, DriverId, PaymentViewer.Driver);

        Assert.That(r.FailureReason, Is.EqualTo("Payment could not be set up."));
        Assert.That(r.FailureReason, Does.Not.Contain("Razorpay"));
        Assert.That(p.FailureReason, Is.EqualTo(RawOrderError), "raw text is still stored");
    }

    [Test]
    public async Task Driver_RefundFailedPayment_GetsGenericMessage_NeverRawText()
    {
        var p = SeedRefundFailed();

        var r = await _service.GetByBookingIdAsync(p.BookingId, DriverId, PaymentViewer.Driver);

        Assert.That(r.FailureReason, Is.EqualTo("Your refund could not be completed automatically."));
        Assert.That(r.FailureReason, Does.Not.Contain("timed out"));
        Assert.That(p.FailureReason, Is.EqualTo(RawRefundError), "raw text is still stored");
    }

    [Test]
    public async Task Manager_SeesTheRawReason_ByBookingId_AndById()
    {
        var failed = SeedFailed();
        var refundFailed = SeedRefundFailed();

        var byBooking = await _service.GetByBookingIdAsync(failed.BookingId, Guid.NewGuid(), PaymentViewer.Admin);
        var byId      = await _service.GetByIdAsync(refundFailed.PaymentId, Guid.NewGuid(), PaymentViewer.Admin);

        Assert.Multiple(() =>
        {
            Assert.That(byBooking.FailureReason, Is.EqualTo(RawOrderError));
            Assert.That(byId.FailureReason, Is.EqualTo(RawRefundError));
        });
    }

    [Test]
    public async Task CapturedPayment_HasNullFailureReason_ForDriverAndManager()
    {
        var p = PaymentEntity.Create(Guid.NewGuid(), DriverId, 20m, "order_2");
        p.MarkPaid("pay_2");
        _repo.Seed(p);

        var asDriver  = await _service.GetByBookingIdAsync(p.BookingId, DriverId, PaymentViewer.Driver);
        var asAdmin = await _service.GetByBookingIdAsync(p.BookingId, Guid.NewGuid(), PaymentViewer.Admin);

        Assert.Multiple(() =>
        {
            Assert.That(asDriver.FailureReason, Is.Null);
            Assert.That(asAdmin.FailureReason, Is.Null);
        });
    }

    [Test]
    public async Task Verify_ReplayOnCapturedPayment_ReturnsNullFailureReason()
    {
        var p = PaymentEntity.Create(Guid.NewGuid(), DriverId, 20m, "order_3");
        _repo.Seed(p);
        var gateway = new FakeGateway { PaymentToReturn = new("pay_3", "order_3", "captured", 2000, "INR") };
        var settlement = new PaymentSettlementService(
            _repo, gateway, new RecordingPublisher(), NullLogger<PaymentSettlementService>.Instance);
        var service = new PaymentService(_repo, gateway, settlement, Secrets.Options(), new FakeManagers());

        var r = await service.VerifyAsync(new()
        {
            BookingId = p.BookingId, RazorpayOrderId = "order_3", RazorpayPaymentId = "pay_3",
            RazorpaySignature = Secrets.CheckoutSignature("order_3", "pay_3")
        }, DriverId);

        Assert.That(r.FailureReason, Is.Null);
    }
}
