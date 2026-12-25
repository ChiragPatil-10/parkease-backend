using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Serilog;
using Serilog.Events;
using Serilog.Formatting.Compact;

namespace ParkEase.ServiceDefaults;

/// <summary>
/// One logging setup for every service.
/// Development: readable text on the console and in logs/ (kept 7 days).
/// Everywhere else: one JSON object per line on the console, for the platform to collect.
/// Both carry the trace id, which is the same in every service that handles one request or its messages.
/// Override with LogOutput:Json and LogOutput:File (true or false).
/// </summary>
public static class ServiceLogging
{
    private const string TextTemplate =
        "[{Timestamp:HH:mm:ss} {Level:u3}] {SourceContext} {TraceId}: {Message:lj}{NewLine}{Exception}";

    private const string FileTemplate =
        "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] {TraceId} {Message:lj}{NewLine}{Exception}";

    /// <summary>A console logger for the time before the configuration is read.</summary>
    public static void UseBootstrapLogger()
        => Log.Logger = new LoggerConfiguration()
            .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
            .WriteTo.Console(outputTemplate: TextTemplate)
            .CreateBootstrapLogger();

    /// <param name="service">Short name, for example "booking". Used for the log file and the Service property.</param>
    public static WebApplicationBuilder AddServiceLogging(this WebApplicationBuilder builder, string service)
    {
        var development = builder.Environment.IsDevelopment();
        var json = builder.Configuration.GetValue("LogOutput:Json", !development);
        var file = builder.Configuration.GetValue("LogOutput:File", development);

        builder.Host.UseSerilog((context, services, logger) =>
        {
            logger
                .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
                .MinimumLevel.Override("Microsoft.EntityFrameworkCore.Database.Command", LogEventLevel.Warning)
                .MinimumLevel.Override("Microsoft.Hosting.Lifetime", LogEventLevel.Information)
                .MinimumLevel.Override("System.Net.Http.HttpClient", LogEventLevel.Warning)
                .ReadFrom.Configuration(context.Configuration)
                .ReadFrom.Services(services)
                .Enrich.FromLogContext()
                .Enrich.WithProperty("Service", service);

            if (json)
                logger.WriteTo.Console(new CompactJsonFormatter());
            else
                logger.WriteTo.Console(outputTemplate: TextTemplate);

            if (file)
                logger.WriteTo.File($"logs/parkease-{service}-.log",
                    outputTemplate: FileTemplate,
                    rollingInterval: RollingInterval.Day,
                    retainedFileCountLimit: 7);
        });
        return builder;
    }

    /// <summary>One line per request. The path is logged without its query string.</summary>
    public static WebApplication UseServiceRequestLogging(this WebApplication app)
    {
        app.UseSerilogRequestLogging(options =>
        {
            options.MessageTemplate = "HTTP {RequestMethod} {RequestPath} responded {StatusCode} in {Elapsed:0.0000}ms";
            // Health probes arrive every few seconds; only a failing one is worth a line.
            options.GetLevel = (context, _, exception) =>
                exception is not null || context.Response.StatusCode >= 500 ? LogEventLevel.Error
                : context.Request.Path.StartsWithSegments("/health") ? LogEventLevel.Debug
                : LogEventLevel.Information;
        });
        return app;
    }
}
