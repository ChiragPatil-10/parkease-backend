using System.Text.Json;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Cors.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ParkEase.Gateway.API.Extensions;

namespace ParkEase.Correctness.Tests;

/// <summary>The Gateway's 429: Retry-After in whole seconds and the standard JSON envelope.</summary>
[TestFixture]
public class GatewayRateLimitRejectionTests
{
    private static readonly RateLimitSettings Settings =
        new(AuthLoginWindow: TimeSpan.FromSeconds(60), DefaultReplenishmentPeriod: TimeSpan.FromSeconds(10));

    // ── Retry-After seconds ──────────────────────────────────────────────────

    [TestCase(2.1, null, 3)]
    [TestCase(0.4, null, 1)]
    [TestCase(59.0, 10.0, 59)]      // the lease's own value wins over the fallback
    [TestCase(null, 60.0, 60)]
    [TestCase(null, 10.0, 10)]
    [TestCase(null, null, 1)]
    [TestCase(0.0, null, 1)]
    [TestCase(0.0, 10.0, 10)]       // a zero lease value falls back
    public void RetryAfterSeconds_RoundsUp_AndIsAtLeastOne(double? lease, double? fallback, int expected)
        => Assert.That(RateLimitRejection.RetryAfterSeconds(
                lease is null ? null : TimeSpan.FromSeconds(lease.Value),
                fallback is null ? null : TimeSpan.FromSeconds(fallback.Value)),
            Is.EqualTo(expected));

    [Test]
    public void Fallback_IsThePolicysWindowOrPeriod()
    {
        Assert.That(RateLimitRejection.FallbackFor("auth-login", Settings), Is.EqualTo(TimeSpan.FromSeconds(60)));
        Assert.That(RateLimitRejection.FallbackFor("payment-ops", Settings), Is.Null);
        Assert.That(RateLimitRejection.FallbackFor(null, Settings), Is.EqualTo(TimeSpan.FromSeconds(10)));
    }

    // ── the response ─────────────────────────────────────────────────────────

    [Test]
    public void Body_IsTheStandardEnvelope_ExactlyAsTheServicesSerialiseIt()
    {
        var servicesShape = JsonSerializer.Serialize(
            ParkEase.Auth.Application.DTOs.ApiResponse<object>.Fail("Too many requests. Please try again later."),
            new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });

        Assert.That(RateLimitRejection.Body, Is.EqualTo(
            "{\"success\":false,\"message\":\"Too many requests. Please try again later.\",\"data\":null,\"errors\":null}"));
        Assert.That(RateLimitRejection.Body, Is.EqualTo(servicesShape));
    }

    [Test]
    public async Task FixedWindowRejection_UsesTheLeaseRetryAfter()
    {
        using var limiter = new FixedWindowRateLimiter(new FixedWindowRateLimiterOptions
        {
            PermitLimit = 1, Window = TimeSpan.FromSeconds(30), QueueLimit = 0, AutoReplenishment = false
        });
        using var granted = limiter.AttemptAcquire();
        using var rejected = limiter.AttemptAcquire();
        Assert.That(rejected.IsAcquired, Is.False);

        var (http, body) = await RejectAsync(rejected, policy: "auth-login");

        Assert.Multiple(() =>
        {
            Assert.That(http.Response.StatusCode, Is.EqualTo(429));
            Assert.That(http.Response.ContentType, Does.StartWith("application/json"));
            Assert.That(int.Parse(http.Response.Headers.RetryAfter.ToString()), Is.InRange(1, 30));
            Assert.That(body, Is.EqualTo(RateLimitRejection.Body));
        });
    }

    [Test]
    public async Task TokenBucketRejection_HasARetryAfter()
    {
        using var limiter = new TokenBucketRateLimiter(new TokenBucketRateLimiterOptions
        {
            TokenLimit = 1, TokensPerPeriod = 1, ReplenishmentPeriod = TimeSpan.FromSeconds(10),
            QueueLimit = 0, AutoReplenishment = false
        });
        using var granted = limiter.AttemptAcquire();
        using var rejected = limiter.AttemptAcquire();

        var (http, _) = await RejectAsync(rejected, policy: null);

        Assert.That(int.Parse(http.Response.Headers.RetryAfter.ToString()), Is.InRange(1, 10));
    }

    [Test]
    public async Task ConcurrencyRejection_HasNoLeaseValue_SoRetryAfterIsOne()
    {
        using var limiter = new ConcurrencyLimiter(new ConcurrencyLimiterOptions { PermitLimit = 1, QueueLimit = 0 });
        using var granted = limiter.AttemptAcquire();
        using var rejected = limiter.AttemptAcquire();
        Assert.That(rejected.TryGetMetadata(MetadataName.RetryAfter, out _), Is.False);

        var (http, body) = await RejectAsync(rejected, policy: "payment-ops");

        Assert.That(http.Response.Headers.RetryAfter.ToString(), Is.EqualTo("1"));
        Assert.That(body, Is.EqualTo(RateLimitRejection.Body));
    }

    [Test]
    public async Task LeaseWithoutRetryAfter_OnTheLoginRoute_FallsBackToTheWindow()
    {
        using var limiter = new ConcurrencyLimiter(new ConcurrencyLimiterOptions { PermitLimit = 1, QueueLimit = 0 });
        using var granted = limiter.AttemptAcquire();
        using var rejected = limiter.AttemptAcquire();

        var (http, _) = await RejectAsync(rejected, policy: "auth-login");

        Assert.That(http.Response.Headers.RetryAfter.ToString(), Is.EqualTo("60"));
    }

    // ── wiring ───────────────────────────────────────────────────────────────

    [Test]
    public void Gateway_RegistersOnRejected_AndExposesRetryAfterThroughCors()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            // Placeholder only so the registration code runs; not a real secret.
            ["Jwt:Secret"] = "placeholder-not-a-real-secret-placeholder-1234567890",
            ["Cors:AllowedOrigins:0"] = "http://localhost:4200",
        }).Build();
        var services = new ServiceCollection().AddLogging();
        services.AddGatewayServices(config);
        using var provider = services.BuildServiceProvider();

        Assert.That(provider.GetRequiredService<IOptions<RateLimiterOptions>>().Value.OnRejected, Is.Not.Null);

        var cors = provider.GetRequiredService<IOptions<CorsOptions>>().Value.GetPolicy("Frontend")!;
        Assert.That(cors.ExposedHeaders, Is.EquivalentTo(new[] { "X-Idempotent-Replay", "Retry-After" }));
    }

    // ── helper ───────────────────────────────────────────────────────────────

    private static async Task<(HttpContext Http, string Body)> RejectAsync(RateLimitLease lease, string? policy)
    {
        var http = new DefaultHttpContext();
        http.Response.Body = new MemoryStream();
        if (policy is not null)
            http.SetEndpoint(new Endpoint(_ => Task.CompletedTask,
                new EndpointMetadataCollection(new EnableRateLimitingAttribute(policy)), "route"));

        await RateLimitRejection.WriteAsync(
            new OnRejectedContext { HttpContext = http, Lease = lease }, Settings, CancellationToken.None);

        http.Response.Body.Position = 0;
        return (http, await new StreamReader(http.Response.Body).ReadToEndAsync());
    }
}
