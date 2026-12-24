using System.Text.Json;
using Microsoft.AspNetCore.Cors.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ParkEase.Gateway.API.Extensions;

namespace ParkEase.Correctness.Tests;

/// <summary>
/// The two password reset routes: anonymous, rate limited by their own per-IP policy, and
/// answered correctly to a browser's CORS preflight. Reads the real Gateway appsettings.json.
/// </summary>
[TestFixture]
public class GatewayPasswordResetRouteTests
{
    private static JsonElement GatewaySettings()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(
                dir.FullName, "src", "Services", "ParkEase.Gateway", "ParkEase.Gateway.API", "appsettings.json");
            if (File.Exists(candidate))
                return JsonDocument.Parse(File.ReadAllText(candidate)).RootElement.Clone();
            dir = dir.Parent;
        }
        throw new FileNotFoundException("Gateway appsettings.json not found above the test output folder.");
    }

    private static ServiceProvider BuildGateway(Dictionary<string, string?>? extra = null)
    {
        var values = new Dictionary<string, string?>
        {
            // Placeholder only so the registration code runs; not a real secret.
            ["Jwt:Secret"] = "placeholder-not-a-real-secret-placeholder-1234567890",
            ["Cors:AllowedOrigins:0"] = "http://localhost:4200",
        };
        if (extra is not null)
            foreach (var kv in extra) values[kv.Key] = kv.Value;

        var services = new ServiceCollection().AddLogging();
        services.AddGatewayServices(new ConfigurationBuilder().AddInMemoryCollection(values).Build());
        return services.BuildServiceProvider();
    }

    // ── routes ───────────────────────────────────────────────────────────────

    [TestCase("auth-forgot-password-route", "/api/v1/auth/forgot-password")]
    [TestCase("auth-reset-password-route", "/api/v1/auth/reset-password")]
    public void Route_IsPostOnly_AnonymousAndUsesThePasswordResetPolicy(string name, string path)
    {
        var route = GatewaySettings().GetProperty("ReverseProxy").GetProperty("Routes").GetProperty(name);

        Assert.Multiple(() =>
        {
            Assert.That(route.GetProperty("ClusterId").GetString(), Is.EqualTo("auth-cluster"));
            Assert.That(route.GetProperty("RateLimiterPolicy").GetString(), Is.EqualTo("auth-password-reset"));
            Assert.That(route.GetProperty("Match").GetProperty("Path").GetString(), Is.EqualTo(path));
            Assert.That(route.GetProperty("Match").GetProperty("Methods").EnumerateArray().Select(m => m.GetString()),
                Is.EqualTo(new[] { "POST" }));
            Assert.That(route.TryGetProperty("AuthorizationPolicy", out _), Is.False);   // anonymous
        });
    }

    [Test]
    public void PasswordResetPolicy_IsFivePerMinutePerIp_AndRegistered()
    {
        var limits = GatewaySettings().GetProperty("RateLimiting");
        Assert.Multiple(() =>
        {
            Assert.That(limits.GetProperty("AuthPasswordResetPermitLimit").GetInt32(), Is.EqualTo(5));
            Assert.That(limits.GetProperty("AuthPasswordResetWindowSeconds").GetInt32(), Is.EqualTo(60));
        });

        using var provider = BuildGateway();
        // PolicyMap is internal to ASP.NET Core, so it is read by reflection.
        var options = provider.GetRequiredService<IOptions<RateLimiterOptions>>().Value;
        var map = (System.Collections.IDictionary)typeof(RateLimiterOptions)
            .GetProperty("PolicyMap", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
            .GetValue(options)!;
        Assert.That(map.Contains("auth-password-reset"),
            Is.True);
    }

    [Test]
    public void RejectionFallback_ForThePasswordResetPolicy_IsItsOwnWindow()
    {
        var settings = new RateLimitSettings(
            AuthLoginWindow: TimeSpan.FromSeconds(60),
            DefaultReplenishmentPeriod: TimeSpan.FromSeconds(10),
            AuthPasswordResetWindow: TimeSpan.FromSeconds(90));

        Assert.That(RateLimitRejection.FallbackFor("auth-password-reset", settings), Is.EqualTo(TimeSpan.FromSeconds(90)));
    }

    // ── CORS preflight ───────────────────────────────────────────────────────

    private static async Task<(HttpContext Http, bool ReachedNext)> PreflightAsync(
        ServiceProvider provider, string path, string origin = "http://localhost:4200")
    {
        var http = new DefaultHttpContext { RequestServices = provider };
        http.Request.Method = "OPTIONS";
        http.Request.Path   = path;
        http.Request.Headers.Origin = origin;
        http.Request.Headers["Access-Control-Request-Method"]  = "POST";
        http.Request.Headers["Access-Control-Request-Headers"] = "content-type";
        // No endpoint is set: YARP's POST-only route does not match an OPTIONS request.

        var reachedNext = false;
        var middleware = new CorsMiddleware(
            _ => { reachedNext = true; return Task.CompletedTask; },
            provider.GetRequiredService<ICorsService>(),
            provider.GetRequiredService<ILoggerFactory>(),
            "Frontend");

        await middleware.Invoke(http, provider.GetRequiredService<ICorsPolicyProvider>());
        return (http, reachedNext);
    }

    [TestCase("/api/v1/auth/forgot-password")]
    [TestCase("/api/v1/auth/reset-password")]
    [TestCase("/api/v1/auth/login")]   // an existing POST-only route behaves the same way
    public async Task Preflight_IsAnsweredByTheCorsMiddleware_EvenThoughTheRouteIsPostOnly(string path)
    {
        using var provider = BuildGateway();

        var (http, reachedNext) = await PreflightAsync(provider, path);

        Assert.Multiple(() =>
        {
            Assert.That(reachedNext, Is.False, "the preflight is answered before routing");
            Assert.That(http.Response.StatusCode, Is.EqualTo(StatusCodes.Status204NoContent));
            Assert.That(http.Response.Headers.AccessControlAllowOrigin.ToString(), Is.EqualTo("http://localhost:4200"));
            Assert.That(http.Response.Headers.AccessControlAllowMethods.ToString(), Does.Contain("POST"));
            Assert.That(http.Response.Headers.AccessControlAllowHeaders.ToString(), Does.Contain("content-type"));
        });
    }

    [Test]
    public async Task Preflight_CarriesTheConfiguredMaxAge_TenMinutesByDefault()
    {
        using var provider = BuildGateway();
        var (http, _) = await PreflightAsync(provider, "/api/v1/auth/forgot-password");
        Assert.That(http.Response.Headers.AccessControlMaxAge.ToString(), Is.EqualTo("600"));

        using var custom = BuildGateway(new() { ["Cors:PreflightMaxAgeMinutes"] = "2" });
        var (http2, _) = await PreflightAsync(custom, "/api/v1/auth/reset-password");
        Assert.That(http2.Response.Headers.AccessControlMaxAge.ToString(), Is.EqualTo("120"));
    }

    [Test]
    public async Task Preflight_FromAnUnknownOrigin_GetsNoAllowOriginHeader()
    {
        using var provider = BuildGateway();

        var (http, _) = await PreflightAsync(provider, "/api/v1/auth/forgot-password", "http://evil.example.test");

        Assert.That(http.Response.Headers.AccessControlAllowOrigin.ToString(), Is.Empty);
    }
}
