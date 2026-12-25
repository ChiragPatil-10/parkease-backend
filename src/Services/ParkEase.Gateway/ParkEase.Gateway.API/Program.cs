using ParkEase.Gateway.API.Extensions;
using ParkEase.ServiceDefaults;
using Serilog;

// ── Bootstrap Serilog ──────────────────────────────────────────────────────
ServiceLogging.UseBootstrapLogger();

try
{
    Log.Information("Starting ParkEase.Gateway service");

    var builder = WebApplication.CreateBuilder(args);

    builder.AddServiceLogging("gateway");
    builder.AddServiceTelemetry("gateway");

    // ── Services ──────────────────────────────────────────────────────────
    builder.Services.AddGatewayServices(builder.Configuration);

    // Gateway's own health endpoint (liveness of the gateway process itself —
    // per-cluster health of each backend is checked separately by YARP's
    // active health checks, configured in appsettings.json).
    // Compression: the host in front (nginx or the platform) does it once for the website and the API, see
    // docs/DEPLOYMENT.md.
    builder.Services.AddHealthChecks();

    // ── Build ─────────────────────────────────────────────────────────────
    var app = builder.Build();

    // ── Middleware pipeline (ORDER MATTERS) ──────────────────────────────
    app.UseTrustedForwardedHeaders(); // first: everything below may look at the caller's address

    app.UseServiceRequestLogging();

    app.UseRouting();

    // CORS BEFORE authentication/authorization/rate limiting so preflight
    // requests are answered without a token and 429 responses still carry
    // CORS headers.
    app.UseCors("Frontend");
    app.UseMiddleware<SessionOriginCheck>();

    // Authentication BEFORE rate limiting, so the rate limiter can read
    // context.User for authenticated-user partitioning.
    app.UseAuthentication();
    app.UseAuthorization();

    app.UseRateLimiter();

    app.MapServiceHealthChecks();

    app.MapReverseProxy();

    app.Run();
}
catch (Exception ex) when (ex is not HostAbortedException)
{
    Log.Fatal(ex, "ParkEase.Gateway terminated unexpectedly");
    Environment.ExitCode = 1;
}
finally
{
    Log.CloseAndFlush();
}

public partial class Program { }
