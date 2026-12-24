using System.Security.Claims;
using System.Text;
using AutoMapper;
using FluentValidation;
using FluentValidation.AspNetCore;
using MassTransit;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using ParkEase.Spot.Application.Interfaces;
using ParkEase.Spot.Application.Mappings;
using ParkEase.Spot.Application.Services;
using ParkEase.Spot.Application.Validators;
using ParkEase.Spot.Domain.Events;
using ParkEase.Spot.Domain.Interfaces;
using ParkEase.Spot.Infrastructure.Data;
using ParkEase.Spot.Infrastructure.Data.Repositories;
using ParkEase.Spot.Infrastructure.Events;
using ParkEase.Spot.Infrastructure.GrpcClients;
using ParkEase.ParkingLot.Grpc;
using Grpc.Net.ClientFactory; // AddGrpcClient / AddInterceptor extension methods

namespace ParkEase.Spot.API.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddSpotServices(
        this IServiceCollection services,
        IConfiguration config)
    {
        // ── 1. PostgreSQL / EF Core ────────────────────────────────────────
        services.AddDbContext<SpotDbContext>(opts =>
            opts.UseNpgsql(
                config.GetConnectionString("DefaultConnection"),
                npgsql => npgsql.MigrationsAssembly(
                    typeof(SpotDbContext).Assembly.FullName)));

        // ── 2. Redis ───────────────────────────────────────────────────────
        services.AddStackExchangeRedisCache(opts =>
        {
            opts.Configuration = config.GetConnectionString("Redis") ?? "localhost:6379";
            opts.InstanceName  = "parkease:spots:";
        });

        // ── 3. AutoMapper ──────────────────────────────────────────────────
        services.AddSingleton<IMapper>(sp =>
        {
            var loggerFactory = sp.GetRequiredService<ILoggerFactory>();
            var cfg = new MapperConfiguration(
                c => c.AddMaps(typeof(SpotProfile).Assembly),
                loggerFactory);
            cfg.AssertConfigurationIsValid();
            return cfg.CreateMapper();
        });

        // ── 4. Repositories ────────────────────────────────────────────────
        services.AddScoped<ISpotRepository,     SpotRepository>();
        services.AddScoped<IAuditLogRepository, AuditLogRepository>();

        // ── 5. Application service ─────────────────────────────────────────
        services.AddScoped<ISpotService, SpotService>();
        services.AddHostedService<ParkEase.Spot.Infrastructure.Background.LotCountSync>();

        // ── 6. MassTransit + RabbitMQ ─────────────────────────────────────
        // Publisher only — no consumers in Spot Service.
        // Booking Service will declare its own queues and bind to these exchanges.
        services.AddMassTransit(x =>
        {
            // No consumers registered here — Spot is publisher-only
            x.UsingRabbitMq((ctx, cfg) =>
            {
                cfg.Host(config["RabbitMq:Host"] ?? "localhost", "/", h =>
                {
                    h.Username(config["RabbitMq:Username"] ?? "guest");
                    h.Password(config["RabbitMq:Password"] ?? "guest");
                });

                // Each event type gets its own fanout exchange automatically.
                // Exchange names will be the fully-qualified type name by default,
                // e.g. ParkEase.Spot.Domain.Events:SpotReservedEvent
                cfg.ConfigureEndpoints(ctx);
            });
        });

        // IEventPublisher → RabbitMqEventPublisher (replaces NoOpEventPublisher)
        services.AddScoped<IEventPublisher, RabbitMqEventPublisher>();

        // ── 7. ParkingLot: gRPC (converted — pair 3 of the internal-calls
        //    migration; ParkingLot.API side converted in pair 2). ────────────
        var lotBaseUrl = config["ParkingLotService:GrpcBaseUrl"]
            ?? throw new InvalidOperationException("ParkingLotService:GrpcBaseUrl is missing.");

        services.AddSingleton<InternalKeyClientInterceptor>();
        services.AddGrpcClient<LotService.LotServiceClient>(o =>
        {
            o.Address = new Uri(lotBaseUrl);
        }).AddInterceptor<InternalKeyClientInterceptor>();

        services.AddScoped<ILotServiceClient, LotServiceClient>();

        // ── 8. FluentValidation ────────────────────────────────────────────
        services.AddFluentValidationAutoValidation();
        services.AddValidatorsFromAssemblyContaining<CreateSpotRequestValidator>();

        // ── 9. JWT Bearer Authentication ───────────────────────────────────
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
