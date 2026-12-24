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

var builder = WebApplication.CreateBuilder(args);

// ── Kestrel: allow HTTP/1.1 (existing REST controllers) AND HTTP/2 (new
//    gRPC service for Notification's user-contact-lookup calls) on the same
//    port — same approach as every other service converted in this migration. ──
// ── Kestrel: dedicated HTTP/2-only endpoint for gRPC on port 6141, separate
//    from the existing REST port (5141). See ParkEase.Spot.API's Program.cs
//    comment for why Http1AndHttp2-on-one-port doesn't actually work without
//    TLS (confirmed via a real local run against Booking). ──────────────────
builder.WebHost.ConfigureKestrel(options =>
{
    options.ListenLocalhost(5141, listenOptions =>
        listenOptions.Protocols = Microsoft.AspNetCore.Server.Kestrel.Core.HttpProtocols.Http1); // REST, explicit alongside gRPC below to avoid relying on launchSettings/config merge behavior
    options.ListenLocalhost(6141, listenOptions =>
        listenOptions.Protocols = Microsoft.AspNetCore.Server.Kestrel.Core.HttpProtocols.Http2); // gRPC-only, cleartext (h2c)
});

// ── Services ──────────────────────────────────────────────────────────────

builder.Services.AddControllers().AddUtcDateTimeConverter();

// ── gRPC (internal, Notification → Auth) ────────────────────────────────────
builder.Services.AddSingleton<ParkEase.Auth.API.Grpc.InternalKeyAuthInterceptor>();
builder.Services.AddGrpc(options =>
    options.Interceptors.Add<ParkEase.Auth.API.Grpc.InternalKeyAuthInterceptor>());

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
builder.Services.AddHealthChecks()
    .AddNpgSql(builder.Configuration.GetConnectionString("DefaultConnection")!);

// ── Build ─────────────────────────────────────────────────────────────────

var app = builder.Build();

// ── Auto-migrate + Seed default Admin ─────────────────────────────────────

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AuthDbContext>();

    try
    {
        await db.Database.MigrateAsync();
    }
    catch (Exception ex)
    {
        Console.WriteLine("Database migration failed: " + ex.Message);
    }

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
                    passwordHash: BCrypt.Net.BCrypt.HashPassword(seed.Password),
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

// 1. Global exception handler — must be FIRST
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
app.MapHealthChecks("/health");

// 6. Controllers
app.MapControllers();

// 7. gRPC (internal, Notification → Auth)
app.MapGrpcService<ParkEase.Auth.API.Services.AuthGrpcService>();

app.Run();

// Accessible to integration tests
public partial class Program { }