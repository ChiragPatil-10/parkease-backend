using ParkEase.Spot.API.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ParkEase.Spot.API.Extensions;
using ParkEase.Spot.API.Middleware;
using ParkEase.Spot.Application.DTOs;
using ParkEase.Spot.Infrastructure.Data;
using Serilog;
using Serilog.Events;

// Must be the very first line
AppContext.SetSwitch("Npgsql.EnableLegacyTimestampBehavior", true);

// Required because ParkingLotService:BaseUrl (appsettings) is currently plain
// http://, not https:// — gRPC over unencrypted HTTP/2 (h2c) needs this
// explicit opt-in on the client, otherwise the LotServiceClient gRPC channel
// throws immediately. Same switch as ParkEase.Booking.API — remove once the
// mTLS follow-up phase moves internal calls onto TLS.
AppContext.SetSwitch("System.Net.Http.SocketsHttpHandler.Http2UnencryptedSupport", true);

// ── Bootstrap Serilog ──────────────────────────────────────────────────────────
Log.Logger = new LoggerConfiguration()
    .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
    .MinimumLevel.Override("Microsoft.EntityFrameworkCore.Database.Command", LogEventLevel.Warning)
    .MinimumLevel.Override("Microsoft.Hosting.Lifetime", LogEventLevel.Information)
    .Enrich.FromLogContext()
    .WriteTo.Console(outputTemplate:
        "[{Timestamp:HH:mm:ss} {Level:u3}] {SourceContext}: {Message:lj}{NewLine}{Exception}")
    .WriteTo.File("logs/parkease-spot-.log",
        rollingInterval: RollingInterval.Day,
        retainedFileCountLimit: 7)
    .CreateBootstrapLogger();

try
{
    Log.Information("Starting ParkEase.Spot service");

    var builder = WebApplication.CreateBuilder(args);

    // ── Kestrel: allow HTTP/1.1 (existing REST controllers) AND HTTP/2 (new
    //    gRPC service) on the same configured port, rather than splitting
    //    onto separate ports. Simpler for local/dev; revisit if Kestrel's
    //    protocol negotiation ever becomes a real bottleneck in practice. ──
    // ── Kestrel: dedicated HTTP/2-only endpoint for gRPC on port 6235, separate
    //    from the existing REST port (5235, left at its default HTTP/1.1
    //    behavior via launchSettings/appsettings). Confirmed via a real local
    //    run that Http1AndHttp2 on ONE port silently downgrades everything to
    //    HTTP/1.1 without TLS — Kestrel can't multiplex without ALPN, which
    //    requires TLS. A dedicated HTTP/2-only port needs no negotiation. ──────
    builder.WebHost.ConfigureKestrel(options =>
    {
        options.ListenLocalhost(5235, listenOptions =>
            listenOptions.Protocols = Microsoft.AspNetCore.Server.Kestrel.Core.HttpProtocols.Http1); // REST, explicit alongside gRPC below to avoid relying on launchSettings/config merge behavior
        options.ListenLocalhost(6235, listenOptions =>
            listenOptions.Protocols = Microsoft.AspNetCore.Server.Kestrel.Core.HttpProtocols.Http2); // gRPC-only, cleartext (h2c)
    });

    // ── Serilog ────────────────────────────────────────────────────────────────
    builder.Host.UseSerilog((ctx, services, config) =>
        config
            .ReadFrom.Configuration(ctx.Configuration)
            .ReadFrom.Services(services)
            .Enrich.FromLogContext()
            .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
            .MinimumLevel.Override("Microsoft.EntityFrameworkCore.Database.Command", LogEventLevel.Warning)
            .MinimumLevel.Override("Microsoft.Hosting.Lifetime", LogEventLevel.Information)
            .WriteTo.Console(outputTemplate:
                "[{Timestamp:HH:mm:ss} {Level:u3}] {SourceContext}: {Message:lj}{NewLine}{Exception}")
            .WriteTo.File("logs/parkease-spot-.log",
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: 7));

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
    builder.Services.AddSingleton<ParkEase.Spot.API.Grpc.InternalKeyAuthInterceptor>();
    builder.Services.AddGrpc(options =>
        options.Interceptors.Add<ParkEase.Spot.API.Grpc.InternalKeyAuthInterceptor>());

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
    builder.Services.AddHealthChecks()
        .AddNpgSql(builder.Configuration.GetConnectionString("DefaultConnection")!)
        .AddRedis(builder.Configuration.GetConnectionString("Redis") ?? "localhost:6379");

    // ── Build ──────────────────────────────────────────────────────────────────
    var app = builder.Build();

    // ── Auto-migrate ───────────────────────────────────────────────────────────
    using (var scope = app.Services.CreateScope())
    {
        var db = scope.ServiceProvider.GetRequiredService<SpotDbContext>();
        try
        {
            await db.Database.MigrateAsync();
            Log.Information("Database migration applied successfully");
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Database migration failed");
        }
    }

    // ── Middleware pipeline (ORDER MATTERS) ────────────────────────────────────

    // 1. Serilog request logging
    app.UseSerilogRequestLogging(opts =>
        opts.MessageTemplate =
            "HTTP {RequestMethod} {RequestPath} responded {StatusCode} in {Elapsed:0.0000}ms");

    // 2. Global exception handler — must come early
    app.UseMiddleware<ExceptionHandlingMiddleware>();

    // 3. Swagger
    app.UseSwagger();
    app.UseSwaggerUI(c =>
        c.SwaggerEndpoint("/swagger/v1/swagger.json", "ParkEase Spot v1"));

    // 4. Routing
    app.UseRouting();

    // 5. Auth — UseAuthentication BEFORE UseAuthorization
    app.UseAuthentication();
    app.UseAuthorization();

    // 6. Health check endpoint
    app.MapHealthChecks("/health");

    // 7. Controllers
    app.MapControllers();

    // 8. gRPC (internal, Booking → Spot) — additive, does not replace the REST surface above
    app.MapGrpcService<ParkEase.Spot.API.Services.SpotGrpcService>();

    app.Run();
}
catch (Exception ex) when (ex is not HostAbortedException)
{
    Log.Fatal(ex, "ParkEase.Spot terminated unexpectedly");
}
finally
{
    Log.CloseAndFlush();
}

public partial class Program { }
