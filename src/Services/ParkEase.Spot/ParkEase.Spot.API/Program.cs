using ParkEase.Spot.API.Json;
using Microsoft.AspNetCore.Mvc;
using ParkEase.Spot.API.Extensions;
using ParkEase.Spot.API.Middleware;
using ParkEase.Spot.Application.DTOs;
using ParkEase.Spot.Infrastructure.Data;
using ParkEase.ServiceDefaults;
using Serilog;

// Must be the very first line
AppContext.SetSwitch("Npgsql.EnableLegacyTimestampBehavior", true);

// Required because ParkingLotService:BaseUrl (appsettings) is currently plain
// http://, not https:// — gRPC over unencrypted HTTP/2 (h2c) needs this
// explicit opt-in on the client, otherwise the LotServiceClient gRPC channel
// throws immediately. Same switch as ParkEase.Booking.API — remove once the
// mTLS follow-up phase moves internal calls onto TLS.
AppContext.SetSwitch("System.Net.Http.SocketsHttpHandler.Http2UnencryptedSupport", true);

// ── Bootstrap Serilog ──────────────────────────────────────────────────────────
ServiceLogging.UseBootstrapLogger();

try
{
    Log.Information("Starting ParkEase.Spot service");

    var builder = WebApplication.CreateBuilder(args);

    // REST and internal gRPC on separate ports; see ServiceEndpoints (Endpoints:Host, RestPort, GrpcPort).
    builder.UseServiceEndpoints(restPort: 5235, grpcPort: 6235);

    builder.AddServiceLogging("spot");
    builder.AddServiceTelemetry("spot");

    // ── Services ───────────────────────────────────────────────────────────────

    // JsonStringEnumConverter applies to both directions: it makes System.Text.Json
    // accept string enum values ("Standard", "FourWheeler") on inbound model
    // binding, matching what response DTOs already emit (SpotType/VehicleType are
    // mapped to string there via AutoMapper) — without it, requests had to send
    // the enum's raw integer value instead.
    builder.Services.AddControllers()
        .AddJsonOptions(opts =>
            opts.JsonSerializerOptions.Converters.Add(
                new System.Text.Json.Serialization.JsonStringEnumConverter()))
        .AddUtcDateTimeConverter();
    builder.Services.AddEndpointsApiExplorer();

    // ── gRPC (internal, Booking → Spot) ───────────────────────────────────────
    builder.Services.AddSingleton<InternalKeyAuthInterceptor>();
    builder.Services.AddGrpc(options =>
        options.Interceptors.Add<InternalKeyAuthInterceptor>());

    // Swagger with JWT support
    builder.Services.AddSwaggerGen(opts =>
    {
        opts.SwaggerDoc("v1", new() { Title = "ParkEase Spot API", Version = "v1" });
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
    builder.Services.AddSpotServices(builder.Configuration);

    // Health checks
    builder.Services.AddServiceHealthChecks(builder.Configuration, usesRedis: true);


    // ── Build ──────────────────────────────────────────────────────────────────
    var app = builder.Build();

    // Applies or checks the migrations; any failure stops the service. False after "--migrate".
    if (!await app.PrepareDatabaseAsync<SpotDbContext>(args))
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
            c.SwaggerEndpoint("/swagger/v1/swagger.json", "ParkEase Spot v1"));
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

    // 8. gRPC (internal, Booking → Spot) — additive, does not replace the REST surface above
    app.MapGrpcService<ParkEase.Spot.API.Services.SpotGrpcService>();

    app.Run();
}
catch (Exception ex) when (ex is not HostAbortedException)
{
    Log.Fatal(ex, "ParkEase.Spot terminated unexpectedly");
    Environment.ExitCode = 1;
}
finally
{
    Log.CloseAndFlush();
}

public partial class Program { }
