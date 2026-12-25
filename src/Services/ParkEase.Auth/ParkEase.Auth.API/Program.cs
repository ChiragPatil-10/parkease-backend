using ParkEase.Auth.API.Seeding;
using ParkEase.Auth.API.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ParkEase.Auth.API.Extensions;
using ParkEase.Auth.API.Middleware;
using ParkEase.Auth.Application.DTOs;
using ParkEase.Auth.Domain.Entities;
using ParkEase.Auth.Domain.Enums;
using ParkEase.Auth.Infrastructure.Data;
using ParkEase.Auth.Application.Interface;
using ParkEase.ServiceDefaults;
using Serilog;

ServiceLogging.UseBootstrapLogger();

try
{

var builder = WebApplication.CreateBuilder(args);

// REST and internal gRPC on separate ports; see ServiceEndpoints (Endpoints:Host, RestPort, GrpcPort).
builder.UseServiceEndpoints(restPort: 5141, grpcPort: 6141);

builder.AddServiceLogging("auth");
builder.AddServiceTelemetry("auth");

// ── Services ──────────────────────────────────────────────────────────────

builder.Services.AddControllers().AddUtcDateTimeConverter();

// ── gRPC (internal, Notification → Auth) ────────────────────────────────────
builder.Services.AddSingleton<InternalKeyAuthInterceptor>();
builder.Services.AddGrpc(options =>
    options.Interceptors.Add<InternalKeyAuthInterceptor>());

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(opts =>
{
    opts.SwaggerDoc("v1", new() { Title = "ParkEase Auth API", Version = "v1" });

    opts.AddSecurityDefinition("Bearer", new Microsoft.OpenApi.Models.OpenApiSecurityScheme
    {
        Name         = "Authorization",
        Type         = Microsoft.OpenApi.Models.SecuritySchemeType.Http,
        Scheme       = "Bearer",
        BearerFormat = "JWT",
        In           = Microsoft.OpenApi.Models.ParameterLocation.Header,
        Description  = "Enter: Bearer {your JWT token}"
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

// Custom validation response (422 instead of 400)
builder.Services.Configure<ApiBehaviorOptions>(options =>
{
    options.InvalidModelStateResponseFactory = context =>
    {
        var errors = context.ModelState
            .Where(kvp => kvp.Value?.Errors.Count > 0)
            .ToDictionary(
                kvp => kvp.Key,
                kvp => kvp.Value!.Errors.Select(e => e.ErrorMessage).ToArray());

        return new UnprocessableEntityObjectResult(
            ApiResponse<object>.ValidationFail(errors));
    };
});

builder.Services.AddAuthServices(builder.Configuration);

// Health checks — YARP's active health check polls this per-cluster
builder.Services.AddServiceHealthChecks(builder.Configuration);

// ── Build ─────────────────────────────────────────────────────────────────

var app = builder.Build();

// ── Migrations + seed default Admin ───────────────────────────────────────

// Applies or checks the migrations; any failure stops the service. False after "--migrate".
if (!await app.PrepareDatabaseAsync<AuthDbContext>(args))
    return;

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AuthDbContext>();

    // ── Seed the first Admin user ─────────────────────────────────────────
    // Only seeds if no Admin user exists yet — safe to run on every startup. The
    // credentials come from configuration (see AdminSeedPolicy); there is no default
    // password. Outside Development a missing/unsafe password aborts startup.
    var needsAdmin = false;
    try
    {
        needsAdmin = !await db.Users.AnyAsync(u => u.Role == UserRole.Admin);
    }
    catch (Exception ex)
    {
        app.Logger.LogError(ex, "Could not check for an existing Admin user: {Message}", ex.Message);
    }

    if (needsAdmin)
    {
        var seed = AdminSeedPolicy.Resolve(builder.Configuration, app.Environment.IsDevelopment());

        if (seed is null)
        {
            app.Logger.LogWarning(
                "No Admin user exists and AdminSeed:Password is not configured — skipping admin seeding. " +
                "Set AdminSeed:Email / AdminSeed:Password (user-secrets) to create one.");
        }
        else
        {
            try
            {
                var admin = User.Create(
                    fullName:     "System Admin",
                    email:        seed.Email,
                    passwordHash: scope.ServiceProvider.GetRequiredService<IPasswordHasher>().Hash(seed.Password),
                    role:         UserRole.Admin);

                await db.Users.AddAsync(admin);
                await db.SaveChangesAsync();

                app.Logger.LogInformation("Initial admin account seeded for {AdminEmail}", seed.Email);
            }
            catch (Exception ex)
            {
                app.Logger.LogError(ex, "Admin seeding failed: {Message}", ex.Message);
            }
        }
    }
}

// ── Middleware pipeline (ORDER MATTERS) ───────────────────────────────────

app.UseServiceRequestLogging();

// 1. Global exception handler — must come early
app.UseMiddleware<ExceptionHandlingMiddleware>();

// 2. Swagger — dev only
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(c =>
        c.SwaggerEndpoint("/swagger/v1/swagger.json", "ParkEase Auth v1"));
}

// 3. Routing
app.UseRouting();

// 4. Auth — UseAuthentication BEFORE UseAuthorization, always
app.UseAuthentication();
app.UseAuthorization();

// 5. Health check endpoint
app.MapServiceHealthChecks();

// 6. Controllers
app.MapControllers();

// 7. gRPC (internal, Notification → Auth)
app.MapGrpcService<ParkEase.Auth.API.Services.AuthGrpcService>();

app.Run();

}
catch (Exception ex) when (ex is not HostAbortedException)
{
    Log.Fatal(ex, "ParkEase.Auth terminated unexpectedly");
    Environment.ExitCode = 1;
}
finally
{
    Log.CloseAndFlush();
}

// Accessible to integration tests
public partial class Program { }