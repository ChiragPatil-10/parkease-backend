using System.Security.Claims;
using System.Text;
using FluentValidation;
using FluentValidation.AspNetCore;
using MassTransit;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using ParkEase.Auth.Application.Interface;
using ParkEase.Auth.Application.Services;
using ParkEase.Auth.Application.Validators;
using ParkEase.Auth.Domain.Interface;
using ParkEase.Auth.Infrastructure.Data;
using ParkEase.Auth.Infrastructure.Data.Repositories;
using ParkEase.Auth.Infrastructure.Events;
using ParkEase.Auth.Infrastructure.Options;
using ParkEase.Auth.Infrastructure.Services;

namespace ParkEase.Auth.API.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddAuthServices(
        this IServiceCollection services,
        IConfiguration config)
    {
        // 1. Options
        services.Configure<JwtOptions>(config.GetSection("Jwt"));
        services.Configure<GoogleOAuthOptions>(config.GetSection("OAuth:Google"));

        // 2. Database
        services.AddDbContext<AuthDbContext>(opts =>
            opts.UseNpgsql(
                config.GetConnectionString("DefaultConnection"),
                npgsql => npgsql.MigrationsAssembly(typeof(AuthDbContext).Assembly.FullName)));

        // 3. Repositories
        services.AddScoped<IUserRepository,               UserRepository>();
        services.AddScoped<IRefreshTokenRepository,       RefreshTokenRepository>();
        services.AddScoped<IPasswordResetTokenRepository, PasswordResetTokenRepository>();
        services.AddScoped<IAuditLogRepository,           AuditLogRepository>();
        services.AddScoped<IManagerApplicationRepository, ManagerApplicationRepository>();

        // 4. Infrastructure services
        services.AddScoped<IPasswordHasher,     PasswordHasher>();
        services.AddScoped<ITokenService,       TokenService>();
        services.AddScoped<IGoogleOAuthService, GoogleOAuthService>();

        // 5. Application services
        services.AddScoped<IAuthService,  AuthService>();
        services.AddScoped<IAdminService, AdminService>();

        // Password reset limits (PasswordReset:ExpiryMinutes = 30, PasswordReset:MaxPerHour = 3)
        var resetSettings = config.GetSection("PasswordReset").Get<PasswordResetSettings>() ?? new PasswordResetSettings();
        services.AddSingleton(resetSettings);
        services.AddScoped<IPasswordResetService, PasswordResetService>();

        // 6. Validation
        services.AddFluentValidationAutoValidation();
        services.AddValidatorsFromAssemblyContaining<RegisterDriverRequestValidator>();

        // 7. HttpClient
        services.AddHttpClient("Google");

        // 7b. MassTransit + RabbitMQ — publish-only (no consumers here; Auth has
        //     nothing to consume). Wired in specifically so IPublishEndpoint is
        //     available for RabbitMqEventPublisher — see build spec §3.
        services.AddMassTransit(x =>
        {
            x.UsingRabbitMq((ctx, cfg) =>
            {
                cfg.Host(config["RabbitMq:Host"] ?? "localhost", "/", h =>
                {
                    h.Username(config["RabbitMq:Username"] ?? "guest");
                    h.Password(config["RabbitMq:Password"] ?? "guest");
                });

                cfg.ConfigureEndpoints(ctx);
            });
        });

        services.AddScoped<IEventPublisher, RabbitMqEventPublisher>();

        // 8. JWT
        var jwtOpts = config.GetSection("Jwt").Get<JwtOptions>()
            ?? throw new InvalidOperationException("Jwt configuration is missing.");

        if (Encoding.UTF8.GetBytes(jwtOpts.Secret).Length < 32)
            throw new InvalidOperationException("Jwt:Secret must be at least 32 bytes.");

        services.AddAuthentication(options =>
        {
            options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
            options.DefaultChallengeScheme    = JwtBearerDefaults.AuthenticationScheme;
        })
        .AddJwtBearer(opts =>
        {
            opts.RequireHttpsMetadata = true;
            opts.SaveToken            = true;
            opts.TokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuer           = true,
                ValidateAudience         = true,
                ValidateLifetime         = true,
                ValidateIssuerSigningKey = true,
                ClockSkew                = TimeSpan.Zero,
                ValidIssuer              = jwtOpts.Issuer,
                ValidAudience            = jwtOpts.Audience,
                RoleClaimType            = ClaimTypes.Role,
                IssuerSigningKey         = new SymmetricSecurityKey(
                    Encoding.UTF8.GetBytes(jwtOpts.Secret))
            };
        });

        services.AddAuthorization();
        return services;
    }
}