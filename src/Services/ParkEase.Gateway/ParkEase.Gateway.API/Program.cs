using ParkEase.Gateway.API.Extensions;
using Serilog;
using Serilog.Events;

// ── Bootstrap Serilog ──────────────────────────────────────────────────────
Log.Logger = new LoggerConfiguration()
    .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
    .MinimumLevel.Override("Microsoft.Hosting.Lifetime", LogEventLevel.Information)
    .Enrich.FromLogContext()
    .WriteTo.Console(outputTemplate:
        "[{Timestamp:HH:mm:ss} {Level:u3}] {SourceContext}: {Message:lj}{NewLine}{Exception}")
    .WriteTo.File("logs/parkease-gateway-.log",
        rollingInterval: RollingInterval.Day,
        retainedFileCountLimit: 7)
    .CreateBootstrapLogger();

try
{
    Log.Information("Starting ParkEase.Gateway service");

    var builder = WebApplication.CreateBuilder(args);

    // ── Serilog ───────────────────────────────────────────────────────────
    builder.Host.UseSerilog((ctx, services, config) =>
        config
            .ReadFrom.Configuration(ctx.Configuration)
            .ReadFrom.Services(services)
            .Enrich.FromLogContext()
            .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
            .MinimumLevel.Override("Microsoft.Hosting.Lifetime", LogEventLevel.Information)
            .WriteTo.Console(outputTemplate:
                "[{Timestamp:HH:mm:ss} {Level:u3}] {SourceContext}: {Message:lj}{NewLine}{Exception}")
            .WriteTo.File("logs/parkease-gateway-.log",
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: 7));

    // ── Services ──────────────────────────────────────────────────────────
    builder.Services.AddGatewayServices(builder.Configuration);

    // Gateway's own health endpoint (liveness of the gateway process itself —
    // per-cluster health of each backend is checked separately by YARP's
    // active health checks, configured in appsettings.json).
    builder.Services.AddHealthChecks();

    // ── Build ─────────────────────────────────────────────────────────────
    var app = builder.Build();

    // ── Middleware pipeline (ORDER MATTERS) ──────────────────────────────
    app.UseSerilogRequestLogging(opts =>
        opts.MessageTemplate =
            "HTTP {RequestMethod} {RequestPath} responded {StatusCode} in {Elapsed:0.0000}ms");

    app.UseRouting();

    // CORS BEFORE authentication/authorization/rate limiting so preflight
    // requests are answered without a token and 429 responses still carry
    // CORS headers.
    app.UseCors("Frontend");

    // Authentication BEFORE rate limiting, so the rate limiter can read
    // context.User for authenticated-user partitioning.
    app.UseAuthentication();
    app.UseAuthorization();

    app.UseRateLimiter();

    app.MapHealthChecks("/health");

    app.MapReverseProxy();

    app.Run();
}
catch (Exception ex)
{
    Log.Fatal(ex, "ParkEase.Gateway terminated unexpectedly");
}
finally
{
    Log.CloseAndFlush();
}
