using System.Security.Claims;
using System.Text;
using AutoMapper;
using FluentValidation;
using FluentValidation.AspNetCore;
using MassTransit;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using ParkEase.Booking.Application.Interfaces;
using ParkEase.Booking.Application.Mappings;
using ParkEase.Booking.Application.Services;
using ParkEase.Booking.Application.Validators;
using ParkEase.Booking.Domain.Interfaces;
using ParkEase.Booking.Infrastructure.Background;
using ParkEase.Booking.Infrastructure.Data;
using ParkEase.Booking.Infrastructure.Data.Repositories;
using ParkEase.Booking.Infrastructure.Events;
using ParkEase.Booking.Infrastructure.Filters;
using ParkEase.Booking.Infrastructure.GrpcClients;
using ParkEase.Booking.Infrastructure.Sagas;
using ParkEase.Spot.Grpc;
using ParkEase.ParkingLot.Grpc;
using ParkEase.Vehicle.Grpc;
using Grpc.Net.ClientFactory; // AddGrpcClient / AddInterceptor extension methods
using BookingService = ParkEase.Booking.Application.Services.BookingService;

namespace ParkEase.Booking.API.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddBookingServices(
        this IServiceCollection services,
        IConfiguration config)
    {
        // ── 1. PostgreSQL / EF Core ────────────────────────────────────────────
        services.AddDbContext<BookingDbContext>(opts =>
            opts.UseNpgsql(
                config.GetConnectionString("DefaultConnection"),
                npgsql => npgsql.MigrationsAssembly(
                    typeof(BookingDbContext).Assembly.FullName)));

        // ── 2. Redis — needed for both the saga's message-level idempotency
        //      filter (§5) and BookingService's HTTP-layer idempotency check (§6).
        //      Same setup as Spot Service.
        services.AddStackExchangeRedisCache(opts =>
        {
            opts.Configuration = config.GetConnectionString("Redis") ?? "localhost:6379";
        });

        // ── 3. AutoMapper ───────────────────────────────────────────────────────
        services.AddSingleton<IMapper>(sp =>
        {
            var loggerFactory = sp.GetRequiredService<ILoggerFactory>();
            var cfg = new MapperConfiguration(
                c => c.AddMaps(typeof(BookingProfile).Assembly),
                loggerFactory);
            cfg.AssertConfigurationIsValid();
            return cfg.CreateMapper();
        });

        // ── 4. Repository ───────────────────────────────────────────────────────
        services.AddScoped<IBookingRepository, BookingRepository>();

        // ── 5. Internal-calls migration: all three of Booking's internal calls
        //    (Spot, ParkingLot, Vehicle) are now gRPC — Booking's HttpClients/
        //    folder has been removed entirely. All three share one
        //    InternalKeyClientInterceptor instance/registration, since all talk
        //    to services using the identical x-internal-key check. ─────────────
        services.AddSingleton<InternalKeyClientInterceptor>();

        services.AddGrpcClient<SpotService.SpotServiceClient>(o =>
        {
            // GrpcBaseUrl (6235), not BaseUrl (5235, REST) — Spot's gRPC server
            // only speaks real HTTP/2 on its dedicated gRPC-only port; the REST
            // port can't serve gRPC without TLS (see Spot's Program.cs comment).
            o.Address = new Uri(
                config["SpotService:GrpcBaseUrl"]
                ?? throw new InvalidOperationException("SpotService:GrpcBaseUrl is missing."));
        }).AddInterceptor<InternalKeyClientInterceptor>();
        services.AddScoped<ISpotServiceClient, SpotServiceClient>();

        services.AddGrpcClient<LotService.LotServiceClient>(o =>
        {
            o.Address = new Uri(
                config["ParkingLotService:GrpcBaseUrl"]
                ?? throw new InvalidOperationException("ParkingLotService:GrpcBaseUrl is missing."));
        }).AddInterceptor<InternalKeyClientInterceptor>();
        services.AddScoped<ILotServiceClient, LotServiceClient>();

        services.AddGrpcClient<VehicleService.VehicleServiceClient>(o =>
        {
            o.Address = new Uri(
                config["VehicleService:GrpcBaseUrl"]
                ?? throw new InvalidOperationException("VehicleService:GrpcBaseUrl is missing."));
        }).AddInterceptor<InternalKeyClientInterceptor>();
        services.AddScoped<IVehicleServiceClient, VehicleServiceClient>();

        // ── 6. Application service ───────────────────────────────────────────────
        services.AddSingleton(
            config.GetSection(BookingRulesOptions.SectionName).Get<BookingRulesOptions>()
            ?? new BookingRulesOptions());
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<BookingCreationValidator>();
        services.AddScoped<IBookingService, BookingService>();
        services.AddScoped<ISagaTrigger, MassTransitSagaTrigger>();

        // ── 7. MassTransit + RabbitMQ + saga + EF repository ─────────────────────
        services.AddMassTransit(x =>
        {
            x.AddSagaStateMachine<BookingFulfillmentStateMachine, BookingState, BookingSagaDefinition>()
                .EntityFrameworkRepository(r =>
                {
                    r.ConcurrencyMode = ConcurrencyMode.Optimistic;
                    r.ExistingDbContext<BookingDbContext>();
                    r.UsePostgres();
                });

            x.UsingRabbitMq((ctx, cfg) =>
            {
                cfg.Host(config["RabbitMq:Host"] ?? "localhost", "/", h =>
                {
                    h.Username(config["RabbitMq:Username"] ?? "guest");
                    h.Password(config["RabbitMq:Password"] ?? "guest");
                });

                // Redis-backed idempotency filter applied globally to every consumer's
                // receive pipeline — protects the saga against RabbitMQ's at-least-once
                // redelivery.
                cfg.UseConsumeFilter(typeof(IdempotencyFilter<>), ctx);

                cfg.ConfigureEndpoints(ctx);
            });
        });

        // IEventPublisher → RabbitMqEventPublisher
        services.AddScoped<IEventPublisher, RabbitMqEventPublisher>();

        // Cancels bookings that stay unpaid (Pending) past BookingRules:PaymentTimeoutMinutes.
        // Registered after MassTransit so the bus is started before the first sweep.
        services.AddHostedService<PendingBookingSweeper>();

        // Ends paid bookings whose driver never arrived, once the paid hours are over.
        services.AddHostedService<NoShowSweeper>();

        // ── 8. FluentValidation ────────────────────────────────────────────────
        services.AddFluentValidationAutoValidation();
        services.AddValidatorsFromAssemblyContaining<CreateBookingRequestValidator>();

        // ── 9. JWT Bearer Authentication ────────────────────────────────────────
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
