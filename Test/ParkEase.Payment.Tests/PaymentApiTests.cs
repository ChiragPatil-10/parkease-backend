using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using ParkEase.Payment.API.Controllers;
using ParkEase.Payment.API.Middleware;
using ParkEase.Payment.Application.Interfaces;
using ParkEase.Payment.Application.Security;
using ParkEase.Payment.Application.Services;
using ParkEase.Payment.Domain.Entities;
using ParkEase.Payment.Infrastructure.Services;

namespace ParkEase.Payment.Tests;

/// <summary>HTTP-level behaviour: status codes of the verify error paths and of the webhook endpoint.</summary>
[TestFixture]
public class PaymentApiTests
{
    private sealed class TestEnv : IWebHostEnvironment
    {
        public string ApplicationName { get; set; } = "test";
        public Microsoft.Extensions.FileProviders.IFileProvider WebRootFileProvider { get; set; } = null!;
        public string WebRootPath { get; set; } = "";
        public string EnvironmentName { get; set; } = Environments.Production;
        public string ContentRootPath { get; set; } = "";
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } = null!;
    }

    private static async Task<int> StatusFor(Exception thrown)
    {
        var middleware = new ExceptionHandlingMiddleware(
            _ => throw thrown, NullLogger<ExceptionHandlingMiddleware>.Instance, new TestEnv());
        var ctx = new DefaultHttpContext();
        ctx.Response.Body = new MemoryStream();

        await middleware.InvokeAsync(ctx);
        return ctx.Response.StatusCode;
    }

    [Test]
    public async Task GatewayFailure_IsReportedAs502() =>
        Assert.That(await StatusFor(new PaymentGatewayException("down")), Is.EqualTo(502));

    [Test]
    public async Task AServiceThatIsDown_IsReportedAs503() =>
        Assert.That(await StatusFor(new ParkEase.Payment.Application.Exceptions.ServiceUnavailableException("x", new Exception())), Is.EqualTo(503));

    [TestCase(typeof(ArgumentException), 400)]
    [TestCase(typeof(UnauthorizedAccessException), 403)]
    [TestCase(typeof(KeyNotFoundException), 404)]
    [TestCase(typeof(InvalidOperationException), 409)]
    public async Task OtherVerifyErrors_KeepTheirStatusCodes(Type exception, int expected) =>
        Assert.That(await StatusFor((Exception)Activator.CreateInstance(exception, "x")!), Is.EqualTo(expected));

    // ── Webhook endpoint ─────────────────────────────────────────────────────

    private static WebhookController Controller(string webhookSecret, byte[] body, string? signature)
    {
        var repo     = new FakePaymentRepository();
        repo.Seed(PaymentEntity.Create(Guid.NewGuid(), Guid.NewGuid(), 20m, "order_abc"));
        var gateway  = new FakeGateway();
        var service  = new PaymentWebhookService(
            repo,
            new PaymentSettlementService(repo, gateway, new RecordingPublisher(), NullLogger<PaymentSettlementService>.Instance),
            Secrets.Options(webhookSecret),
            NullLogger<PaymentWebhookService>.Instance);

        var http = new DefaultHttpContext();
        http.Request.Body = new MemoryStream(body);
        if (signature is not null) http.Request.Headers["X-Razorpay-Signature"] = signature;

        return new WebhookController(service) { ControllerContext = new ControllerContext { HttpContext = http } };
    }

    private static readonly byte[] Event =
        Encoding.UTF8.GetBytes("""{"event":"payment.authorized","payload":{}}""");

    [Test]
    public async Task Webhook_ValidSignature_Returns200()
    {
        var result = await Controller(Secrets.WebhookSecret, Event,
            RazorpaySignature.ComputeHex(Secrets.WebhookSecret, Event)).Receive(CancellationToken.None);

        Assert.That(((OkObjectResult)result).StatusCode, Is.EqualTo(200));
    }

    [Test]
    public async Task Webhook_InvalidSignature_Returns400()
    {
        var result = await Controller(Secrets.WebhookSecret, Event, "deadbeef").Receive(CancellationToken.None);

        Assert.That(((BadRequestObjectResult)result).StatusCode, Is.EqualTo(400));
    }

    [Test]
    public async Task Webhook_MissingSignatureHeader_Returns400()
    {
        var result = await Controller(Secrets.WebhookSecret, Event, null).Receive(CancellationToken.None);

        Assert.That(result, Is.TypeOf<BadRequestObjectResult>());
    }

    [Test]
    public async Task Webhook_NotConfigured_Returns503()
    {
        var result = await Controller("", Event, "anything").Receive(CancellationToken.None);

        Assert.That(((ObjectResult)result).StatusCode, Is.EqualTo(503));
    }
}
