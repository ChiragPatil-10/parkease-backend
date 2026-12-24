using System.Security.Claims;
using System.Text;
using AutoMapper;
using FluentValidation;
using FluentValidation.AspNetCore;
using MassTransit;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using ParkEase.Vehicle.Application.Interfaces;
using ParkEase.Vehicle.Application.Mappings;
using ParkEase.Vehicle.Application.Services;
using ParkEase.Vehicle.Application.Validators;
using ParkEase.Vehicle.Domain.Interfaces;
using ParkEase.Vehicle.Infrastructure.Data;
using ParkEase.Vehicle.Infrastructure.Data.Repositories;
using ParkEase.Vehicle.Infrastructure.Events;
using ParkEase.Vehicle.Infrastructure.GrpcClients;
using ParkEase.Booking.Grpc;
using Grpc.Net.ClientFactory; // AddGrpcClient / AddInterceptor extension methods

namespace ParkEase.Vehicle.API.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddVehicleServices(
        this IServiceCollection services,
        IConfiguration config)
    {
        // ── 1. PostgreSQL / EF Core ────────────────────────────────────────
        services.AddDbContext<VehicleDbContext>(opts =>
            opts.UseNpgsql(
                config.GetConnectionString("DefaultConnection"),
                npgsql => npgsql.MigrationsAssembly(
                    typeof(VehicleDbContext).Assembly.FullName)));

        // NOTE: No Redis / IDistributedCache registration — Vehicle Service has no caching need.

        // ── 2. AutoMapper ──────────────────────────────────────────────────
        services.AddSingleton<IMapper>(sp =>
        {
            var loggerFactory = sp.GetRequiredService<ILoggerFactory>();
            var cfg = new MapperConfiguration(
                c => c.AddMaps(typeof(VehicleProfile).Assembly),
                loggerFactory);
            cfg.AssertConfigurationIsValid();
            return cfg.CreateMapper();
        });

        // ── 3. Repositories ────────────────────────────────────────────────
        services.AddScoped<IVehicleRepository, VehicleRepository>();

        // ── 4. Application service ─────────────────────────────────────────
        services.AddScoped<IVehicleService, VehicleService>();

        // ── 5. Booking Service client: gRPC (pair 5 of the internal-calls
        //    migration; Booking.API's server side converted alongside this). ───
        services.AddSingleton<InternalKeyClientInterceptor>();
        services.AddGrpcClient<ActiveBookingsService.ActiveBookingsServiceClient>(o =>
        {
            o.Address = new Uri(
                config["BookingService:GrpcBaseUrl"]
                ?? throw new InvalidOperationException("BookingService:GrpcBaseUrl is missing."));
        }).AddInterceptor<InternalKeyClientInterceptor>();
        services.AddScoped<IBookingServiceClient, BookingServiceClient>();

        // ── 6. MassTransit + RabbitMQ ───────────────────────────────────────
        // Publisher only — no consumers in Vehicle Service.
        // Booking Service will declare its own queues and bind to these exchanges.
        services.AddMassTransit(x =>
        {
            // No consumers registered here — Vehicle is publisher-only
            x.UsingRabbitMq((ctx, cfg) =>
            {
                cfg.Host(config["RabbitMq:Host"] ?? "localhost", "/", h =>
                {
                    h.Username(config["RabbitMq:Username"] ?? "guest");
                    h.Password(config["RabbitMq:Password"] ?? "guest");
                });

                // Each event type gets its own fanout exchange automatically.
                // Exchange names will be the fully-qualified type name by default,
                // e.g. ParkEase.Vehicle.Domain.Events:VehicleDeactivatedEvent
                cfg.ConfigureEndpoints(ctx);
            });
        });

        // IEventPublisher → RabbitMqEventPublisher
        services.AddScoped<IEventPublisher, RabbitMqEventPublisher>();

        // ── 7. FluentValidation ─────────────────────────────────────────────
        services.AddFluentValidationAutoValidation();
        services.AddValidatorsFromAssemblyContaining<CreateVehicleRequestValidator>();

        // ── 8. JWT Bearer Authentication ────────────────────────────────────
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
