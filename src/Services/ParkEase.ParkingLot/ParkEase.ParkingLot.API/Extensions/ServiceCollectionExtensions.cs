using System.Security.Claims;
using System.Text;
using AutoMapper;
using FluentValidation;
using FluentValidation.AspNetCore;
using MassTransit;                                           // ← NEW
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using ParkEase.Auth.Grpc;
using ParkEase.Booking.Grpc;
using ParkEase.ParkingLot.API.GrpcClients;
using ParkEase.ParkingLot.Application.Interfaces;
using ParkEase.ParkingLot.Application.Mappings;
using ParkEase.ParkingLot.Application.Services;
using ParkEase.ParkingLot.Application.Validators;
using ParkEase.ParkingLot.Domain.Events;
using ParkEase.ParkingLot.Domain.Interfaces;
using ParkEase.ParkingLot.Infrastructure.Data;
using ParkEase.ParkingLot.Infrastructure.Data.Repositories;
using ParkEase.ParkingLot.Infrastructure.Events;
using ParkEase.ParkingLot.Infrastructure.Geocoding;

namespace ParkEase.ParkingLot.API.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddParkingLotServices(
        this IServiceCollection services,
        IConfiguration config)
    {
        // ── 1. PostgreSQL / EF Core ───────────────────────────────────────
        services.AddDbContext<ParkingLotDbContext>(opts =>
            opts.UseNpgsql(
                config.GetConnectionString("DefaultConnection"),
                npgsql => npgsql.MigrationsAssembly(
                    typeof(ParkingLotDbContext).Assembly.FullName)));

        // ── 2. Redis ──────────────────────────────────────────────────────
        services.AddStackExchangeRedisCache(opts =>
        {
            opts.Configuration = config.GetConnectionString("Redis") ?? "localhost:6379";
            opts.InstanceName  = "parkease:";
        });

        // ── 3. AutoMapper ─────────────────────────────────────────────────
        services.AddSingleton<IMapper>(sp =>
        {
            var loggerFactory = sp.GetRequiredService<ILoggerFactory>();
            var cfg = new MapperConfiguration(
                c => c.AddMaps(typeof(ParkingLotProfile).Assembly),
                loggerFactory);
            cfg.AssertConfigurationIsValid();
            return cfg.CreateMapper();
        });

        // ── 4. Repository ─────────────────────────────────────────────────
        services.AddScoped<IParkingLotRepository, ParkingLotRepository>();

        // ── 5. Nominatim geocoding service ────────────────────────────────
        services.AddHttpClient<NominatimService>(client =>
        {
            client.BaseAddress = new Uri("https://nominatim.openstreetmap.org/");
            client.DefaultRequestHeaders.UserAgent.ParseAdd(
                "ParkEase/1.0 (parking system; contact@parkease.com)");
            client.Timeout = TimeSpan.FromSeconds(10);
        });

        services.AddScoped<INominatimService>(sp =>
            sp.GetRequiredService<NominatimService>());

        // ── 5b. Auth gRPC client (manager names for admin lists) ──────────
        // Mirrors Notification's setup: same proto, same interceptor, same config keys
        // (AuthService:GrpcBaseUrl for the address, InternalApi:ServiceKey for the key).
        services.AddSingleton<InternalKeyClientInterceptor>();
        services.AddGrpcClient<AuthInternalService.AuthInternalServiceClient>(o =>
        {
            o.Address = new Uri(config["AuthService:GrpcBaseUrl"] ?? "http://localhost:6141");
        }).AddInterceptor<InternalKeyClientInterceptor>();
        services.AddScoped<IManagerNameResolver, AuthManagerNameResolver>();

        // ── 5c. Booking gRPC client (active bookings, before a lot is deleted) ─
        services.AddGrpcClient<ActiveBookingsService.ActiveBookingsServiceClient>(o =>
        {
            o.Address = new Uri(config["BookingService:GrpcBaseUrl"] ?? "http://localhost:6199");
        }).AddInterceptor<InternalKeyClientInterceptor>();
        services.AddScoped<ILotBookingsClient, LotBookingsClient>();

        // ── 6. Application service ────────────────────────────────────────
        services.AddScoped<IParkingLotService, ParkingLotService>();

        // ── 7. MassTransit + RabbitMQ ─────────────────────────────────────
        // Publisher-only — no consumers in ParkingLot Service.
        // Booking / Notification services bind their own queues to these exchanges.
        services.AddMassTransit(x =>
        {
            // No consumers registered — ParkingLot is publisher-only
            x.UsingRabbitMq((ctx, cfg) =>
            {
                cfg.Host(config["RabbitMq:Host"] ?? "localhost", "/", h =>
                {
                    h.Username(config["RabbitMq:Username"] ?? "guest");
                    h.Password(config["RabbitMq:Password"] ?? "guest");
                });

                // Each event type gets its own fanout exchange automatically.
                // Exchange names are the fully-qualified type name, e.g.
                // ParkEase.ParkingLot.Domain.Events:LotAvailabilityUpdatedEvent
                cfg.ConfigureEndpoints(ctx);
            });
        });

        // ── 8. Event publisher ────────────────────────────────────────────
        // CHANGED: NoOpEventPublisher → RabbitMqEventPublisher
        services.AddScoped<IEventPublisher, RabbitMqEventPublisher>();

        // ── 9. FluentValidation ───────────────────────────────────────────
        services.AddFluentValidationAutoValidation();
        services.AddValidatorsFromAssemblyContaining<CreateLotRequestValidator>();

        // ── 10. JWT Bearer Authentication ──────────────────────────────────
        var secret = config["Jwt:Secret"] is { } jwtSecretValue && !string.IsNullOrWhiteSpace(jwtSecretValue)
            ? jwtSecretValue
            : throw new InvalidOperationException(
                "Jwt:Secret is missing. Set it with user-secrets (Development) or the Jwt__Secret environment variable.");

        services.AddAuthentication(opts =>
            {
                opts.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
                opts.DefaultChallengeScheme    = JwtBearerDefaults.AuthenticationScheme;
            })
            .AddJwtBearer(opts =>
            {
                opts.RequireHttpsMetadata = false;
                opts.SaveToken            = true;
                opts.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer           = true,
                    ValidateAudience         = true,
                    ValidateLifetime         = true,
                    ValidateIssuerSigningKey = true,
                    ClockSkew                = TimeSpan.Zero,
                    RoleClaimType            = ClaimTypes.Role,
                    ValidIssuer              = config["Jwt:Issuer"],
                    ValidAudience            = config["Jwt:Audience"],
                    IssuerSigningKey         = new SymmetricSecurityKey(
                                                  Encoding.UTF8.GetBytes(secret))
                };
            });

        services.AddAuthorization();

        return services;
    }
}