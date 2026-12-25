using ParkEase.Booking.API.Json;
using Microsoft.AspNetCore.Mvc;
using ParkEase.Booking.API.Extensions;
using ParkEase.Booking.API.Middleware;
using ParkEase.Booking.Application.DTOs;
using ParkEase.Booking.Infrastructure.Data;
using ParkEase.ServiceDefaults;
using Serilog;

// Must be the very first line
AppContext.SetSwitch("Npgsql.EnableLegacyTimestampBehavior", true);

// Required because SpotService:BaseUrl (appsettings) is currently plain
// http://, not https:// — gRPC over unencrypted HTTP/2 (h2c) needs this
// explicit opt-in on the client, otherwise the SpotServiceClient gRPC channel
// throws immediately. Remove this once the mTLS follow-up phase moves
// internal calls onto TLS, since it won't be needed (or safe to leave on)
// past local/dev use.
AppContext.SetSwitch("System.Net.Http.SocketsHttpHandler.Http2UnencryptedSupport", true);

// ── Bootstrap Serilog ──────────────────────────────────────────────────────────
ServiceLogging.UseBootstrapLogger();

try
{
    Log.Information("Starting ParkEase.Booking service");

    var builder = WebApplication.CreateBuilder(args);

    // REST and internal gRPC on separate ports; see ServiceEndpoints (Endpoints:Host, RestPort, GrpcPort).
    builder.UseServiceEndpoints(restPort: 5199, grpcPort: 6199);

    builder.AddServiceLogging("booking");
    builder.AddServiceTelemetry("booking");

    // ── Services ───────────────────────────────────────────────────────────────

    builder.Services.AddControllers().AddUtcDateTimeConverter();
    builder.Services.AddEndpointsApiExplorer();

    // ── gRPC server (internal, Vehicle → Booking) ───────────────────────────
    builder.Services.AddSingleton<InternalKeyAuthInterceptor>();
    builder.Services.AddGrpc(options =>
        options.Interceptors.Add<InternalKeyAuthInterceptor>());

    // Swagger with JWT support
    builder.Services.AddSwaggerGen(opts =>
    {
        opts.SwaggerDoc("v1", new() { Title = "ParkEase Booking API", Version = "v1" });
        opts.AddSecurityDefinition("Bearer", new Microsoft.OpenApi.Models.OpenApiSecurityScheme
        {
            Name        = "Authorization",
            Type        = Microsoft.OpenApi.Models.SecuritySchemeType.Http,
            Scheme      = "Bearer",
            BearerFormat = "JWT",
            In          = Microsoft.OpenApi.Models.ParameterLocation.Header,
            Description = "Enter: Bearer {your JWT token}"
        });
        opts.AddSecurityRequirement(new Microsoft.OpenApi.Models.OpenApiSecurityRequirement
        {
            {
                new Microsoft.OpenApi.Models.OpenApiSecurityScheme
                {
                    Reference = new Microsoft.OpenApi.Models.OpenApiReference
                    {
                        Type = Microsoft.OpenApi.Models.ReferenceType.SecurityScheme,
                        Id   = "Bearer"
                    }
                },
                Array.Empty<string>()
            }
        });
    });

    // Custom validation → 422 instead of 400, with the underlying field errors
    // included instead of discarded, so callers can see exactly what failed.
    builder.Services.Configure<ApiBehaviorOptions>(options =>
        options.InvalidModelStateResponseFactory = context =>
        {
            var errors = context.ModelState
                .Where(kvp => kvp.Value?.Errors.Count > 0)
                .ToDictionary(
                    kvp => kvp.Key,
                    kvp => kvp.Value!.Errors.Select(e => e.ErrorMessage).ToArray());

            return new UnprocessableEntityObjectResult(
                ApiResponse<object>.ValidationFail(errors));
        });

    // All service registrations
    builder.Services.AddBookingServices(builder.Configuration);

    // Health checks
    builder.Services.AddServiceHealthChecks(builder.Configuration, usesRedis: true);


    // ── Build ──────────────────────────────────────────────────────────────────
    var app = builder.Build();

    // Applies or checks the migrations; any failure stops the service. False after "--migrate".
    if (!await app.PrepareDatabaseAsync<BookingDbContext>(args))
        return;

    // ── Middleware pipeline (ORDER MATTERS) ────────────────────────────────────

    // 1. Serilog request logging
    app.UseServiceRequestLogging();

    // 2. Global exception handler — must come early
    app.UseMiddleware<ExceptionHandlingMiddleware>();

    // 3. Swagger, Development only
    if (app.Environment.IsDevelopment())
    {
        app.UseSwagger();
        app.UseSwaggerUI(c =>
            c.SwaggerEndpoint("/swagger/v1/swagger.json", "ParkEase Booking v1"));
    }

    // 4. Routing
    app.UseRouting();

    // 5. Auth — UseAuthentication BEFORE UseAuthorization
    app.UseAuthentication();
    app.UseAuthorization();

    // 6. Health check endpoint
    app.MapServiceHealthChecks();

    // 7. Controllers
    app.MapControllers();

    // 8. gRPC server (internal, Vehicle → Booking)
    app.MapGrpcService<ParkEase.Booking.API.Services.ActiveBookingsGrpcService>();

    app.Run();
}
catch (Exception ex) when (ex is not HostAbortedException)
{
    Log.Fatal(ex, "ParkEase.Booking terminated unexpectedly");
    Environment.ExitCode = 1;
}
finally
{
    Log.CloseAndFlush();
}

public partial class Program { }