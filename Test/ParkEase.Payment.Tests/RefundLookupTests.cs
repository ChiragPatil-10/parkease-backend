using System.Net;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using ParkEase.Payment.Application.Interfaces;
using ParkEase.Payment.Domain.Entities;
using ParkEase.Payment.Domain.Enums;
using ParkEase.Payment.Domain.Events;
using ParkEase.Payment.Infrastructure.Gateway;
using ParkEase.Payment.Infrastructure.Services;

namespace ParkEase.Payment.Tests;

/// <summary>A refund request that failed may have been carried out. ParkEase asks Razorpay before it says "failed".</summary>
[TestFixture]
public class RefundLookupTests
{
    private static readonly PaymentGatewayException LostAnswer = new("timeout", isTemporary: true);

    private FakeGateway           _gateway   = null!;
    private FakePaymentRepository _repo      = null!;
    private RecordingPublisher    _publisher = null!;
    private PaymentEntity         _payment   = null!;

    [SetUp]
    public void SetUp()
    {
        _gateway   = new FakeGateway();
        _repo      = new FakePaymentRepository();
        _publisher = new RecordingPublisher();
        _payment   = PaymentEntity.Create(Guid.NewGuid(), Guid.NewGuid(), 120m, "order_1");
        _payment.MarkPaid("pay_1");
        _repo.Seed(_payment);
    }

    private Task<bool> Refund(CancellationToken ct = default) =>
        new PaymentSettlementService(_repo, _gateway, _publisher, NullLogger<PaymentSettlementService>.Instance)
        {
            RefundLookupDelays = [TimeSpan.Zero, TimeSpan.Zero, TimeSpan.Zero]
        }.RefundAsync(_payment, ct);

    [Test]
    public async Task LostAnswer_ButTheRefundExists_IsRecordedAsRefunded_AndAnnouncedOnce()
    {
        _gateway.RefundFailure = LostAnswer;
        _gateway.FoundRefunds.Enqueue("rfnd_real");

        Assert.That(await Refund(), Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(_payment.Status, Is.EqualTo(PaymentStatus.Refunded));
            Assert.That(_payment.RefundId, Is.EqualTo("rfnd_real"));
            Assert.That(_payment.FailureReason, Is.Null);
            Assert.That(_publisher.Count<PaymentRefundedEvent>(), Is.EqualTo(1));
            Assert.That(_gateway.RefundCalls, Is.EqualTo(1), "a refund is never sent twice");
        });
    }

    [Test]
    public async Task LostAnswer_AndTheRefundAppearsLater_IsFound()
    {
        _gateway.RefundFailure = LostAnswer;
        _gateway.FoundRefunds.Enqueue(null);
        _gateway.FoundRefunds.Enqueue(LostAnswer); // the second look fails as well
        _gateway.FoundRefunds.Enqueue("rfnd_late");

        Assert.That(await Refund(), Is.True);
        Assert.That(_payment.RefundId, Is.EqualTo("rfnd_late"));
        Assert.That(_gateway.RefundCalls, Is.EqualTo(1));
    }

    [Test]
    public async Task LostAnswer_AndNoRefund_IsRefundFailed_WithTheFirstReason()
    {
        _gateway.RefundFailure = LostAnswer;

        Assert.That(await Refund(), Is.False);
        Assert.Multiple(() =>
        {
            Assert.That(_payment.Status, Is.EqualTo(PaymentStatus.RefundFailed));
            Assert.That(_payment.FailureReason, Is.EqualTo("timeout"));
            Assert.That(_gateway.LookupCalls, Is.EqualTo(3));
            Assert.That(_gateway.RefundCalls, Is.EqualTo(1));
            Assert.That(_publisher.Messages, Is.Empty);
        });
    }

    [Test]
    public async Task AlreadyRefunded_AfterAnEarlierAttemptThatWasNotSaved_IsRecordedAsRefunded()
    {
        _gateway.RefundFailure = new PaymentGatewayException("HTTP 400: fully refunded already");
        _gateway.FoundRefunds.Enqueue("rfnd_earlier");

        Assert.That(await Refund(), Is.True);
        Assert.That(_payment.RefundId, Is.EqualTo("rfnd_earlier"));
    }

    [Test]
    public async Task ClearRefusal_IsLookedUpOnlyOnce()
    {
        _gateway.RefundFailure = new PaymentGatewayException("HTTP 400");

        Assert.That(await Refund(), Is.False);
        Assert.That(_gateway.LookupCalls, Is.EqualTo(1));
    }

    [Test]
    public void Shutdown_WhileLooking_LeavesThePaymentUntouched_SoTheMessageComesAgain()
    {
        using var stop = new CancellationTokenSource();
        _gateway.RefundFailure = LostAnswer;
        _gateway.OnLookup = stop.Cancel;

        Assert.CatchAsync<OperationCanceledException>(() => Refund(stop.Token));
        Assert.That(_payment.Status, Is.EqualTo(PaymentStatus.Captured));
    }

    // ── The request to Razorpay ──────────────────────────────────────────────

    private sealed class Answer(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public HttpRequestMessage? Request { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Request = request;
            return Task.FromResult(new HttpResponseMessage(status)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json")
            });
        }
    }

    private static RazorpayOrderClient Client(Answer answer) => new(
        new HttpClient(answer) { BaseAddress = new Uri("https://razorpay.test/") },
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Razorpay:KeyId"] = Secrets.KeyId, ["Razorpay:KeySecret"] = Secrets.KeySecret
        }).Build(),
        NullLogger<RazorpayOrderClient>.Instance);

    [TestCase("""{"items":[{"id":"rfnd_1","amount":12000,"status":"processed"}]}""", "rfnd_1")]
    [TestCase("""{"items":[{"id":"rfnd_1","amount":12000,"status":"pending"}]}""", "rfnd_1")]
    [TestCase("""{"items":[{"id":"rfnd_0","amount":12000,"status":"failed"},{"id":"rfnd_1","amount":12000,"status":"processed"}]}""", "rfnd_1")]
    [TestCase("""{"items":[{"id":"rfnd_1","amount":12000,"status":"failed"}]}""", null)]
    [TestCase("""{"items":[{"id":"rfnd_1","amount":500,"status":"processed"}]}""", null)] // only a part of it
    [TestCase("""{"items":[]}""", null)]
    public async Task FindRefund_TakesOnlyAFullRefundThatDidNotFail(string body, string? expected)
    {
        var answer = new Answer(HttpStatusCode.OK, body);

        Assert.That(await Client(answer).FindRefundAsync("pay_1", 12000), Is.EqualTo(expected));
        Assert.That(answer.Request!.Method, Is.EqualTo(HttpMethod.Get));
        Assert.That(answer.Request.RequestUri!.AbsolutePath, Is.EqualTo("/v1/payments/pay_1/refunds"));
    }

    [TestCase("{}")]
    [TestCase("not json")]
    public void FindRefund_WithAnUnreadableAnswer_Throws(string body) =>
        Assert.ThrowsAsync<PaymentGatewayException>(
            () => Client(new Answer(HttpStatusCode.OK, body)).FindRefundAsync("pay_1", 12000));

    [Test]
    public void Refund_AcceptedWithAnUnreadableAnswer_CountsAsALostAnswer()
    {
        var ex = Assert.ThrowsAsync<PaymentGatewayException>(
            () => Client(new Answer(HttpStatusCode.OK, "not json")).RefundPaymentAsync("pay_1", 12000, Guid.NewGuid()));
        Assert.That(ex!.IsTemporary, Is.True);
    }
}
