using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace ParkEase.ServiceDefaults;

/// <summary>
///   /health/live   the process answers; checks nothing else
///   /health/ready  the service can do its work: the database answers. The Gateway uses this one.
///   /health        every dependency by name, for people and monitoring
/// Redis and RabbitMQ are reported as Degraded, never as Unhealthy: the services keep working without them, so a
/// stopped cache must not take the whole site down.
/// </summary>
public static class ServiceHealth
{
    public const string ReadyTag = "ready";

    public static IServiceCollection AddServiceHealthChecks(
        this IServiceCollection services, IConfiguration config, bool usesRedis = false)
    {
        var checks = services.AddHealthChecks()
            .AddNpgSql(ServiceDatabase.ConnectionString(config), name: "database",
                tags: new[] { ReadyTag }, timeout: TimeSpan.FromSeconds(3));

        if (usesRedis)
            checks.AddRedis(config.GetConnectionString("Redis") ?? "localhost:6379", name: "redis",
                failureStatus: HealthStatus.Degraded, timeout: TimeSpan.FromSeconds(3));

        return services;
    }

    public static WebApplication MapServiceHealthChecks(this WebApplication app)
    {
        app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
        app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = c => c.Tags.Contains(ReadyTag) });
        app.MapHealthChecks("/health", new HealthCheckOptions { ResponseWriter = WriteReport });
        return app;
    }

    /// <summary>Names and states only. Error texts can hold host names, so they stay in the log.</summary>
    private static Task WriteReport(HttpContext context, HealthReport report)
        => context.Response.WriteAsJsonAsync(new
        {
            status = report.Status.ToString(),
            checks = report.Entries.ToDictionary(e => e.Key, e => e.Value.Status.ToString())
        });
}
