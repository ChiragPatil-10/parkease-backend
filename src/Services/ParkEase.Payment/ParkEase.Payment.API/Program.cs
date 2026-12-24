using ParkEase.Payment.API.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ParkEase.Payment.API.Extensions;
using ParkEase.Payment.API.Middleware;
using ParkEase.Payment.Application.DTOs;
using ParkEase.Payment.Infrastructure.Persistence;
using Serilog;
using Serilog.Events;

// Must be the very first line
AppContext.SetSwitch("Npgsql.EnableLegacyTimestampBehavior", true);

// ── Bootstrap Serilog ──────────────────────────────────────────────────────────
Log.Logger = new LoggerConfiguration()
    .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
    .MinimumLevel.Override("Microsoft.EntityFrameworkCore.Database.Command", LogEventLevel.Warning)
    .MinimumLevel.Override("Microsoft.Hosting.Lifetime", LogEventLevel.Information)
    .Enrich.FromLogContext()
    .WriteTo.Console(outputTemplate:
        "[{Timestamp:HH:mm:ss} {Level:u3}] {SourceContext}: {Message:lj}{NewLine}{Exception}")
    .WriteTo.File("logs/parkease-payment-.log",
        rollingInterval: RollingInterval.Day,
        retainedFileCountLimit: 7)
    .CreateBootstrapLogger();

try
{
    Log.Information("Starting ParkEase.Payment service");

    var builder = WebApplication.CreateBuilder(args);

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
            .WriteTo.File("logs/parkease-payment-.log",
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: 7));

    // ── Services ───────────────────────────────────────────────────────────────

    builder.Services.AddControllers().AddUtcDateTimeConverter();
    builder.Services.AddEndpointsApiExplorer();

    // Swagger with JWT support
    builder.Services.AddSwaggerGen(opts =>
    {
        opts.SwaggerDoc("v1", new() { Title = "ParkEase Payment API", Version = "v1" });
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
    builder.Services.AddPaymentServices(builder.Configuration);

    // Health checks
    builder.Services.AddHealthChecks()
        .AddNpgSql(builder.Configuration.GetConnectionString("DefaultConnection")!)
        .AddRedis(builder.Configuration.GetConnectionString("Redis") ?? "localhost:6379");

    // ── Build ──────────────────────────────────────────────────────────────────
    var app = builder.Build();

    // ── Auto-migrate ───────────────────────────────────────────────────────────
    // NOTE: migration failures are re-thrown (not just logged) so the service
    // fails fast at startup instead of running against a stale/missing schema.
    using (var scope = app.Services.CreateScope())
    {
        var db = scope.ServiceProvider.GetRequiredService<PaymentDbContext>();
        try
        {
            await db.Database.MigrateAsync();
            Log.Information("Database migration applied successfully");
        }
        catch (Exception ex)
        {
            Log.Fatal(ex, "Database migration failed — aborting startup");
            throw;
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
        c.SwaggerEndpoint("/swagger/v1/swagger.json", "ParkEase Payment v1"));

    // 4. Routing
    app.UseRouting();

    // 5. Auth — UseAuthentication BEFORE UseAuthorization
    app.UseAuthentication();
    app.UseAuthorization();

    // 6. Health check endpoint
    app.MapHealthChecks("/health");

    // 7. Controllers
    app.MapControllers();

    app.Run();
}
catch (Exception ex) when (ex is not HostAbortedException)
{
    Log.Fatal(ex, "ParkEase.Payment terminated unexpectedly");
    Environment.ExitCode = 1;
}
finally
{
    Log.CloseAndFlush();
}

public partial class Program { }
