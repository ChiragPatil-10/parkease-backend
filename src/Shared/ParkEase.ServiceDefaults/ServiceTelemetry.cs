using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using OpenTelemetry;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace ParkEase.ServiceDefaults;

/// <summary>
/// Traces and metrics. Nothing is sent anywhere until the standard variable OTEL_EXPORTER_OTLP_ENDPOINT names a
/// collector (OTEL_EXPORTER_OTLP_PROTOCOL and OTEL_EXPORTER_OTLP_HEADERS work too). Without a collector the traces
/// still exist inside the services, so one trace id follows a request through HTTP, gRPC and RabbitMQ in the logs.
/// Request durations per route (http.server.request.duration) are the source for p50, p95 and p99.
/// </summary>
public static class ServiceTelemetry
{
    /// <summary>Every ParkEase meter and activity source starts with this.</summary>
    public const string SourcePrefix = "ParkEase.";

    public static WebApplicationBuilder AddServiceTelemetry(this WebApplicationBuilder builder, string service)
    {
        var telemetry = builder.Services.AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService($"parkease-{service}"))
            .WithTracing(tracing => tracing
                .AddAspNetCoreInstrumentation(options =>
                    options.Filter = context => !context.Request.Path.StartsWithSegments("/health"))
                .AddHttpClientInstrumentation() // the gRPC clients run on HttpClient
                .AddSource("Npgsql", "MassTransit", "Yarp.ReverseProxy", SourcePrefix + "*"))
            .WithMetrics(metrics => metrics
                .AddAspNetCoreInstrumentation()
                .AddHttpClientInstrumentation()
                .AddRuntimeInstrumentation()
                .AddMeter("Npgsql", "MassTransit", SourcePrefix + "*"));

        if (!string.IsNullOrWhiteSpace(builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"]))
            telemetry.UseOtlpExporter();

        return builder;
    }
}
