using System.Security.Claims;
using System.Text;
using MassTransit;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using ParkEase.Booking.Grpc;
using ParkEase.Payment.Application.Interfaces;
using ParkEase.Payment.Application.Options;
using ParkEase.Payment.Application.Services;
using ParkEase.Payment.Infrastructure.Consumers;
using ParkEase.Payment.Infrastructure.Events;
using ParkEase.Payment.Infrastructure.Filters;
using ParkEase.Payment.Infrastructure.Gateway;
using ParkEase.Payment.Infrastructure.GrpcClients;
using ParkEase.Payment.Infrastructure.Persistence;
using ParkEase.Payment.Infrastructure.Persistence.Repositories;
using ParkEase.Payment.Infrastructure.Services;

namespace ParkEase.Payment.API.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddPaymentServices(
        this IServiceCollection services,
        IConfiguration config)
    {
        // ── 1. PostgreSQL / EF Core ────────────────────────────────────────────
        services.AddDbContext<PaymentDbContext>(opts =>
            opts.UseNpgsql(
                config.GetConnectionString("DefaultConnection"),
                npgsql => npgsql.MigrationsAssembly(
                    typeof(PaymentDbContext).Assembly.FullName)));

        // ── 2. Redis — backs the MassTransit-level IdempotencyFilter<T> for all
        //      three consumers (same pattern as Booking's saga consumers).
        services.AddStackExchangeRedisCache(opts =>
        {
            opts.Configuration = config.GetConnectionString("Redis") ?? "localhost:6379";
        });

        // ── 3. Repository ───────────────────────────────────────────────────────
        services.AddScoped<IPaymentRepository, PaymentRepository>();

        // ── 4. Razorpay gateway client ───────────────────────────────────────────
        services.AddHttpClient<IPaymentGatewayClient, RazorpayOrderClient>(client =>
        {
            client.BaseAddress = new Uri(
                config["Razorpay:BaseUrl"] ?? "https://api.razorpay.com/");
            client.Timeout = TimeSpan.FromSeconds(15);
        });

        // ── 5. Application services ──────────────────────────────────────────────
        services.AddSingleton(new RazorpayOptions
        {
            KeyId         = config["Razorpay:KeyId"]         ?? string.Empty,
            KeySecret     = config["Razorpay:KeySecret"]     ?? string.Empty,
            WebhookSecret = config["Razorpay:WebhookSecret"] ?? string.Empty
        });
        services.AddScoped<IPaymentSettlementService, PaymentSettlementService>();
        services.AddScoped<PaymentService>();

        // ── 5b. Booking gRPC client: which manager owns the lot of a booking ──────
        services.AddSingleton<InternalKeyClientInterceptor>();
        services.AddGrpcClient<ActiveBookingsService.ActiveBookingsServiceClient>(o =>
        {
            o.Address = new Uri(config["BookingService:GrpcBaseUrl"] ?? "http://localhost:6199");
        }).AddInterceptor<InternalKeyClientInterceptor>();
        services.AddScoped<IBookingManagerLookup, BookingManagerLookup>();
        services.AddScoped<PaymentWebhookService>();

        // ── 6. MassTransit + RabbitMQ + consumers ─────────────────────────────────
        services.AddMassTransit(x =>
        {
            x.AddConsumer<BookingCreatedEventConsumer>();
            x.AddConsumer<BookingCompletedEventConsumer>();
            x.AddConsumer<BookingCancelledEventConsumer>();
            x.AddPaymentOutbox();

            // Unique per-service prefix so Payment's queue names never collide with
            // another service's identically-named consumer classes (e.g. Notification
            // also has a BookingCreatedEventConsumer) — without this, MassTransit's
            // default naming would put both services on the SAME shared queue and they'd
            // compete for messages instead of each getting their own copy.
            x.SetEndpointNameFormatter(new KebabCaseEndpointNameFormatter("payment", false));

            x.UsingRabbitMq((ctx, cfg) =>
            {
                cfg.Host(config["RabbitMq:Host"] ?? "localhost", "/", h =>
                {
                    h.Username(config["RabbitMq:Username"] ?? "guest");
                    h.Password(config["RabbitMq:Password"] ?? "guest");
                });

                // Redis-backed idempotency filter applied globally to every consumer's
                // receive pipeline — protects against RabbitMQ's at-least-once redelivery.
                cfg.UseConsumeFilter(typeof(IdempotencyFilter<>), ctx);

                // A few quick retries (e.g. when a concurrent verify just changed the payment row);
                // bounded on purpose — after this the message goes to the _error queue.
                cfg.UseMessageRetry(r => r.Intervals(
                    TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(10)));

                cfg.ConfigureEndpoints(ctx);
            });
        });

        // IEventPublisher → RabbitMqEventPublisher
        services.AddScoped<IEventPublisher, RabbitMqEventPublisher>();

        // ── 7. JWT Bearer Authentication — identical to every other service, since
        //      tokens are minted by Auth and validated everywhere. ───────────────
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