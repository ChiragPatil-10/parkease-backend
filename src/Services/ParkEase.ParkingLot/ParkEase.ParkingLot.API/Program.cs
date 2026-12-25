using ParkEase.ParkingLot.API.Json;
using Microsoft.AspNetCore.Mvc;
using ParkEase.ParkingLot.API.Extensions;
using ParkEase.ParkingLot.API.Middleware;
using ParkEase.ParkingLot.Application.DTOs;
using ParkEase.ParkingLot.Infrastructure.Data;
using ParkEase.ServiceDefaults;
using Serilog;

AppContext.SetSwitch("Npgsql.EnableLegacyTimestampBehavior", true);


// ── Bootstrap Serilog ─────────────────────────────────────────────────────
ServiceLogging.UseBootstrapLogger();

try
{
    Log.Information("Starting ParkEase.ParkingLot service");

    var builder = WebApplication.CreateBuilder(args);

    // REST and internal gRPC on separate ports; see ServiceEndpoints (Endpoints:Host, RestPort, GrpcPort).
    builder.UseServiceEndpoints(restPort: 5286, grpcPort: 6286);

    builder.AddServiceLogging("parkinglot");
    builder.AddServiceTelemetry("parkinglot");

    // ── Services ──────────────────────────────────────────────────────────

    builder.Services.AddControllers().AddUtcDateTimeConverter();
    builder.Services.AddEndpointsApiExplorer();

    // ── gRPC (internal, Booking → ParkingLot AND Spot → ParkingLot) ─────────
    builder.Services.AddSingleton<InternalKeyAuthInterceptor>();
    builder.Services.AddGrpc(options =>
        options.Interceptors.Add<InternalKeyAuthInterceptor>());

    // Swagger with JWT support
    builder.Services.AddSwaggerGen(opts =>
    {
        opts.SwaggerDoc("v1", new() { Title = "ParkEase ParkingLot API", Version = "v1" });
        opts.AddSecurityDefinition("Bearer", new Microsoft.OpenApi.Models.OpenApiSecurityScheme
        {
            Name = "Authorization",
            Type = Microsoft.OpenApi.Models.SecuritySchemeType.Http,
            Scheme = "Bearer",
            BearerFormat = "JWT",
            In = Microsoft.OpenApi.Models.ParameterLocation.Header,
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

    // All service registrations (DB, Redis, Repos, Services, JWT, Validation)
    builder.Services.AddParkingLotServices(builder.Configuration);

    // Health checks
    builder.Services.AddServiceHealthChecks(builder.Configuration, usesRedis: true);

    // ── Build ─────────────────────────────────────────────────────────────
    var app = builder.Build();

    // Applies or checks the migrations; any failure stops the service. False after "--migrate".
    if (!await app.PrepareDatabaseAsync<ParkingLotDbContext>(args))
        return;

    // ── Middleware pipeline (ORDER MATTERS) ───────────────────────────────

    // 1. Serilog request logging
    app.UseServiceRequestLogging();

    // 2. Global exception handler — must be FIRST
    app.UseMiddleware<ExceptionHandlingMiddleware>();

    // 3. Swagger, Development only
    if (app.Environment.IsDevelopment())
    {
        app.UseSwagger();
        app.UseSwaggerUI(c =>
            c.SwaggerEndpoint("/swagger/v1/swagger.json", "ParkEase ParkingLot v1"));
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

    // 8. gRPC (internal, Booking → ParkingLot AND Spot → ParkingLot)
    app.MapGrpcService<ParkEase.ParkingLot.API.Services.LotGrpcService>();

    app.Run();
}
catch (Exception ex) when (ex is not HostAbortedException)
{
    Log.Fatal(ex, "ParkEase.ParkingLot terminated unexpectedly");
    Environment.ExitCode = 1;
}
finally
{
    Log.CloseAndFlush();
}

public partial class Program { }