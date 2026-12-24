using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using ParkEase.Booking.Application.Sagas;
using ParkEase.Payment.Application.Security;
using ParkEase.Payment.Application.Services;
using ParkEase.Payment.Domain.Entities;
using ParkEase.Payment.Domain.Enums;
using ParkEase.Payment.Domain.Events;
using ParkEase.Payment.Infrastructure.Services;

namespace ParkEase.Payment.Tests;

[TestFixture]
public class PaymentWebhookTests
{
    private const string OrderId   = "order_abc";
    private const string PaymentId = "pay_123";

    private static readonly Guid BookingId = Guid.NewGuid();
    private static readonly Guid DriverId  = Guid.NewGuid();

    private FakePaymentRepository _repo      = null!;
    private FakeGateway           _gateway   = null!;
    private RecordingPublisher    _publisher = null!;
    private PaymentEntity         _payment   = null!;

    [SetUp]
    public void SetUp()
    {
        _repo      = new FakePaymentRepository();
        _gateway   = new FakeGateway();
        _publisher = new RecordingPublisher();
        _payment   = PaymentEntity.Create(BookingId, DriverId, 20m, OrderId);
        _repo.Seed(_payment);
    }

    private PaymentWebhookService Webhook(string webhookSecret = Secrets.WebhookSecret) =>
        new(_repo,
            new PaymentSettlementService(_repo, _gateway, _publisher, NullLogger<PaymentSettlementService>.Instance),
            Secrets.Options(webhookSecret),
            NullLogger<PaymentWebhookService>.Instance);

    private static byte[] Body(string eventName = "payment.captured", string orderId = OrderId,
        string paymentId = PaymentId, long amount = 2000, string status = "captured", string currency = "INR")
    {
        var payload = new Dictionary<string, object>
        {
            ["payment"] = new { entity = new { id = paymentId, order_id = orderId, amount, currency, status } }
        };
        if (eventName == "order.paid")
            payload["order"] = new { entity = new { id = orderId, amount_paid = amount, status = "paid" } };

        return JsonSerializer.SerializeToUtf8Bytes(new { entity = "event", @event = eventName, payload });
    }

    private static string Sign(byte[] body, string secret = Secrets.WebhookSecret) =>
        RazorpaySignature.ComputeHex(secret, body);

    [TestCase("payment.captured")]
    [TestCase("order.paid")]
    public async Task ValidSignature_ConfirmsThePayment(string eventName)
    {
        var body = Body(eventName);

        var result = await Webhook().HandleAsync(body, Sign(body));

        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo(WebhookResult.Processed));
            Assert.That(_payment.Status, Is.EqualTo(PaymentStatus.Captured));
            Assert.That(_payment.RazorpayPaymentId, Is.EqualTo(PaymentId));
            Assert.That(_publisher.Messages.OfType<PaymentPaidEvent>().Single(),
                Is.EqualTo(new PaymentPaidEvent(BookingId, PaymentId)));
        });
    }

    [Test]
    public async Task InvalidSignature_IsRejected_AndNothingChanges()
    {
        var body = Body();

        var result = await Webhook().HandleAsync(body, Sign(body, "some-other-secret"));

        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo(WebhookResult.InvalidSignature));
            Assert.That(_payment.Status, Is.EqualTo(PaymentStatus.Created));
            Assert.That(_publisher.Messages, Is.Empty);
        });
    }

    [Test]
    public async Task ABodyChangedAfterSigning_IsRejected()
    {
        var body      = Body(amount: 2000);
        var signature = Sign(body);
        var tampered  = Body(amount: 1);

        Assert.That(await Webhook().HandleAsync(tampered, signature), Is.EqualTo(WebhookResult.InvalidSignature));
        Assert.That(_payment.Status, Is.EqualTo(PaymentStatus.Created));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("not-hex")]
    public async Task MissingOrGarbageSignature_IsRejected(string? signature)
    {
        Assert.That(await Webhook().HandleAsync(Body(), signature), Is.EqualTo(WebhookResult.InvalidSignature));
        Assert.That(_payment.Status, Is.EqualTo(PaymentStatus.Created));
    }

    [Test]
    public async Task NoWebhookSecretConfigured_NothingIsAccepted()
    {
        var body = Body();

        // Even a signature made with an empty secret must not be accepted.
        var result = await Webhook(webhookSecret: "").HandleAsync(body, Sign(body, "x"));

        Assert.That(result, Is.EqualTo(WebhookResult.NotConfigured));
        Assert.That(_payment.Status, Is.EqualTo(PaymentStatus.Created));
    }

    [Test]
    public async Task UnknownOrder_IsIgnored()
    {
        var body = Body(orderId: "order_unknown");

        Assert.That(await Webhook().HandleAsync(body, Sign(body)), Is.EqualTo(WebhookResult.Ignored));
        Assert.That(_payment.Status, Is.EqualTo(PaymentStatus.Created));
    }

    [TestCase(1999L, "captured", "INR")]
    [TestCase(2000L, "captured", "USD")]
    [TestCase(2000L, "authorized", "INR")]
    public async Task AmountCurrencyOrStatusMismatch_DoesNotConfirm(long amount, string status, string currency)
    {
        var body = Body(amount: amount, status: status, currency: currency);

        Assert.That(await Webhook().HandleAsync(body, Sign(body)), Is.EqualTo(WebhookResult.Ignored));
        Assert.That(_payment.Status, Is.EqualTo(PaymentStatus.Created));
        Assert.That(_publisher.Messages, Is.Empty);
    }

    [Test]
    public async Task OtherEvents_AreIgnored()
    {
        var body = Body("payment.failed", status: "failed");

        Assert.That(await Webhook().HandleAsync(body, Sign(body)), Is.EqualTo(WebhookResult.Ignored));
        Assert.That(_payment.Status, Is.EqualTo(PaymentStatus.Created));
    }

    [Test]
    public async Task RazorpayRetryingTheSameWebhook_CapturesOnce()
    {
        var body = Body();
        var sig  = Sign(body);

        await Webhook().HandleAsync(body, sig);
        await Webhook().HandleAsync(body, sig);

        Assert.Multiple(() =>
        {
            Assert.That(_payment.Status, Is.EqualTo(PaymentStatus.Captured));
            Assert.That(_publisher.Count<PaymentCapturedEvent>(), Is.EqualTo(1));
            Assert.That(_gateway.RefundCalls, Is.Zero);
        });
    }

    [Test]
    public async Task WebhookThenVerify_ForTheSamePayment_IsIdempotent()
    {
        var body = Body();
        await Webhook().HandleAsync(body, Sign(body));

        var service = new PaymentService(
            _repo,
            _gateway,
            new PaymentSettlementService(_repo, _gateway, _publisher, NullLogger<PaymentSettlementService>.Instance),
            Secrets.Options(),
            new FakeManagers());

        var response = await service.VerifyAsync(new()
        {
            BookingId = BookingId, RazorpayOrderId = OrderId, RazorpayPaymentId = PaymentId,
            RazorpaySignature = Secrets.CheckoutSignature(OrderId, PaymentId)
        }, DriverId);

        Assert.Multiple(() =>
        {
            Assert.That(response.Status, Is.EqualTo("Captured"));
            Assert.That(_publisher.Count<PaymentCapturedEvent>(), Is.EqualTo(1));
            Assert.That(_gateway.FetchCalls, Is.Zero, "an already-recorded payment needs no Razorpay fetch");
        });
    }

    [Test]
    public async Task PaymentArrivingByWebhookAfterTheBookingWasCancelled_IsRefunded()
    {
        _payment.MarkVoided();
        var body = Body();

        var result = await Webhook().HandleAsync(body, Sign(body));

        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo(WebhookResult.Processed));
            Assert.That(_payment.Status, Is.EqualTo(PaymentStatus.Refunded));
            Assert.That(_gateway.RefundCalls, Is.EqualTo(1));
            Assert.That(_publisher.Count<PaymentPaidEvent>(), Is.Zero, "a cancelled booking must not be confirmed");
        });
    }

    [Test]
    public async Task LegacyHeldPayment_IsNotTouchedByAWebhook()
    {
        var legacy = PaymentEntity.Create(Guid.NewGuid(), DriverId, 20m, "order_legacy");
        typeof(PaymentEntity).GetProperty(nameof(PaymentEntity.Status))!.SetValue(legacy, PaymentStatus.Held);
        _repo.Seed(legacy);
        var body = Body(orderId: "order_legacy");

        await Webhook().HandleAsync(body, Sign(body));

        Assert.That(legacy.Status, Is.EqualTo(PaymentStatus.Held));
        Assert.That(_publisher.Messages, Is.Empty);
    }
}
