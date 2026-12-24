using System.Security.Claims;
using System.Text;
using MassTransit;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using ParkEase.Notification.Application.Interfaces;
using ParkEase.Notification.Application.Services;
using ParkEase.Notification.Domain.Interfaces;
using ParkEase.Notification.Infrastructure.Consumers;
using ParkEase.Notification.Infrastructure.Data;
using ParkEase.Notification.Infrastructure.Data.Repositories;
using ParkEase.Notification.Infrastructure.Email;
using ParkEase.Notification.Infrastructure.Filters;
using ParkEase.Notification.Infrastructure.GrpcClients;
using ParkEase.Auth.Grpc;
using Grpc.Net.ClientFactory; // AddGrpcClient / AddInterceptor extension methods
using ParkEase.Notification.Infrastructure.Templates;

namespace ParkEase.Notification.API.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddNotificationServices(
        this IServiceCollection services,
        IConfiguration config)
    {
        // ── 1. PostgreSQL / EF Core ────────────────────────────────────────────
        services.AddDbContext<NotificationDbContext>(opts =>
            opts.UseNpgsql(
                config.GetConnectionString("DefaultConnection"),
                npgsql => npgsql.MigrationsAssembly(
                    typeof(NotificationDbContext).Assembly.FullName)));

        // ── 2. Redis — backs the MassTransit-level IdempotencyFilter<T>, same
        //      pattern as Payment/Booking. ─────────────────────────────────────
        services.AddStackExchangeRedisCache(opts =>
        {
            opts.Configuration = config.GetConnectionString("Redis") ?? "localhost:6379";
        });

        // ── 3. Repositories ─────────────────────────────────────────────────────
        services.AddScoped<INotificationRepository,   NotificationRepository>();
        services.AddScoped<IBookingContextRepository, BookingContextRepository>();

        // ── 4. Auth service client: gRPC (pair 6, final pair of the
        //    internal-calls migration; Auth.API's server side converted
        //    alongside this). ────────────────────────────────────────────────
        services.AddSingleton<InternalKeyClientInterceptor>();
        services.AddGrpcClient<AuthInternalService.AuthInternalServiceClient>(o =>
        {
            o.Address = new Uri(config["AuthService:GrpcBaseUrl"] ?? "http://localhost:6141");
        }).AddInterceptor<InternalKeyClientInterceptor>();
        services.AddScoped<IAuthServiceClient, AuthServiceClient>();

        // ── 5. Email sender + template renderer ───────────────────────────────
        services.AddScoped<IEmailSender, BrevoEmailSender>();
        services.AddScoped<IEmailTemplateService, EmailTemplateService>();

        // ── 6. Application service ───────────────────────────────────────────────
        services.AddScoped<INotificationService, NotificationService>();

        // ── 7. MassTransit + RabbitMQ + consumers ─────────────────────────────────
        services.AddMassTransit(x =>
        {
            x.AddConsumer<BookingCreatedEventConsumer>();
            x.AddConsumer<BookingConfirmedEventConsumer>();
            x.AddConsumer<BookingCancelledEventConsumer>();
            x.AddConsumer<BookingCompletedEventConsumer>();
            x.AddConsumer<BookingNoShowEventConsumer>();
            x.AddConsumer<PaymentCapturedEventConsumer>();
            x.AddConsumer<PaymentRefundedEventConsumer>();
            x.AddConsumer<VehicleDeactivatedEventConsumer>();
            x.AddConsumer<LotApprovedEventConsumer>();
            x.AddConsumer<LotRejectedEventConsumer>();
            x.AddConsumer<ManagerApplicationApprovedEventConsumer>();
            x.AddConsumer<ManagerApplicationRejectedEventConsumer>();
            x.AddConsumer<UserSuspendedEventConsumer>();
            x.AddConsumer<UserReactivatedEventConsumer>();
            x.AddConsumer<PasswordChangedEventConsumer>();
            x.AddConsumer<PasswordResetRequestedEventConsumer>();
            x.AddConsumer<UserRegisteredEventConsumer>();

            // Unique per-service prefix so Notification's queue names never collide with
            // another service's identically-named consumer classes (e.g. Payment also has
            // a BookingCreatedEventConsumer) — without this, MassTransit's default naming
            // would put both services on the SAME shared queue and they'd compete for
            // messages instead of each reliably getting their own copy.
            x.SetEndpointNameFormatter(new KebabCaseEndpointNameFormatter("notification", false));

            x.UsingRabbitMq((ctx, cfg) =>
            {
                cfg.Host(config["RabbitMq:Host"] ?? "localhost", "/", h =>
                {
                    h.Username(config["RabbitMq:Username"] ?? "guest");
                    h.Password(config["RabbitMq:Password"] ?? "guest");
                });

                // Redis-backed idempotency filter, applied globally.
                cfg.UseConsumeFilter(typeof(IdempotencyFilter<>), ctx);

                // Retry with backoff on transient failures (e.g. SMTP hiccups) —
                // per spec §4. NotificationService already swallows send failures
                // into a Failed log row, so this mainly protects against transient
                // infra failures (DB/Redis/Auth-lookup blips) before that point.
                cfg.UseMessageRetry(r => r.Intervals(
                    TimeSpan.FromSeconds(5),
                    TimeSpan.FromSeconds(15),
                    TimeSpan.FromSeconds(30)));

                cfg.ConfigureEndpoints(ctx);
            });
        });

        // ── 8. JWT Bearer Authentication — for the optional history endpoint ────
        // var secret = config["Jwt:Secret"]
        //     ?? throw new InvalidOperationException("Jwt:Secret is missing.");

        // services.AddAuthentication(opts =>
        //     {
        //         opts.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
        //         opts.DefaultChallengeScheme    = JwtBearerDefaults.AuthenticationScheme;
        //     })
        //     .AddJwtBearer(opts =>
        //     {
        //         opts.RequireHttpsMetadata = false;
        //         opts.SaveToken            = true;
        //         opts.TokenValidationParameters = new TokenValidationParameters
        //         {
        //             ValidateIssuer           = true,
        //             ValidateAudience         = true,
        //             ValidateLifetime         = true,
        //             ValidateIssuerSigningKey = true,
        //             ClockSkew                = TimeSpan.Zero,
        //             RoleClaimType            = ClaimTypes.Role,
        //             ValidIssuer              = config["Jwt:Issuer"],
        //             ValidAudience            = config["Jwt:Audience"],
        //             IssuerSigningKey         = new SymmetricSecurityKey(
        //                                           Encoding.UTF8.GetBytes(secret))
        //         };
        //     });

        var secret = config["Jwt:Secret"] is { } jwtSecretValue && !string.IsNullOrWhiteSpace(jwtSecretValue)
            ? jwtSecretValue
            : throw new InvalidOperationException(
                "Jwt:Secret is missing. Set it with user-secrets (Development) or the Jwt__Secret environment variable.");

        services.AddAuthentication(options =>
        {
            options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
            options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
        })
        .AddJwtBearer(options =>
        {
            options.RequireHttpsMetadata = false;
            options.SaveToken = true;

            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidateAudience = true,
                ValidateLifetime = true,
                ValidateIssuerSigningKey = true,
                ClockSkew = TimeSpan.Zero,
                RoleClaimType = ClaimTypes.Role,
                ValidIssuer = config["Jwt:Issuer"],
                ValidAudience = config["Jwt:Audience"],
                IssuerSigningKey = new SymmetricSecurityKey(
                    Encoding.UTF8.GetBytes(secret))
            };
            });


        services.AddAuthorization();

        return services;
    }
}