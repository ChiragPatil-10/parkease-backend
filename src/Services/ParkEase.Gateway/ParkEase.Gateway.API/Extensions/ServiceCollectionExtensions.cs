using System.Security.Claims;
using System.Text;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.IdentityModel.Tokens;

namespace ParkEase.Gateway.API.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddGatewayServices(
        this IServiceCollection services,
        IConfiguration config)
    {
        // 1. YARP — routes/clusters are defined in appsettings.json under "ReverseProxy"
        services.AddReverseProxy()
            .LoadFromConfig(config.GetSection("ReverseProxy"));

        // CORS — allowed origins come from configuration (Cors:AllowedOrigins).
        // Credentials are allowed for the refresh cookie (see ParkEase.Auth RefreshCookie), so the origins must be
        // exact: a wildcard would let every website use a visitor's session.
        var allowedOrigins = config.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
        if (allowedOrigins.Any(o => o.Contains('*')))
            throw new InvalidOperationException("Cors:AllowedOrigins must list exact origins, without *.");

        services.AddCors(options =>
        {
            options.AddPolicy("Frontend", policy => policy
                .WithOrigins(allowedOrigins)
                // The browser may cache the preflight answer, so it stops sending an OPTIONS
                // request before every call (Cors:PreflightMaxAgeMinutes, default 10).
                .SetPreflightMaxAge(TimeSpan.FromMinutes(config.GetValue("Cors:PreflightMaxAgeMinutes", 10)))
                .AllowCredentials()
                .AllowAnyHeader()
                .WithMethods("GET", "POST", "PUT", "PATCH", "DELETE", "OPTIONS")
                .WithExposedHeaders("X-Idempotent-Replay", "Retry-After"));
        });

        // 2. JWT — same secret/issuer/audience as ParkEase.Auth and every other
        //    downstream service. NOTE: every backend service already validates
        //    the JWT itself and enforces its own [Authorize] attributes, so this
        //    is NOT duplicating authorization here — the Gateway only needs the
        //    ClaimsPrincipal populated so the rate limiter can partition by user
        //    id instead of falling back to IP for authenticated callers.
        var jwtSecret   = config["Jwt:Secret"] is { } jwtSecretValue && !string.IsNullOrWhiteSpace(jwtSecretValue)
            ? jwtSecretValue
            : throw new InvalidOperationException(
                "Jwt:Secret is missing. Set it with user-secrets (Development) or the Jwt__Secret environment variable.");
        var jwtIssuer   = config["Jwt:Issuer"]   ?? "ParkEase.Auth";
        var jwtAudience = config["Jwt:Audience"] ?? "ParkEase";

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
                ValidIssuer              = jwtIssuer,
                ValidAudience            = jwtAudience,
                IssuerSigningKey         = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSecret))
            };

            // Missing/invalid/expired tokens should NOT fail the request here —
            // public routes (login, register, health) have no token at all, and
            // protected routes are still guarded by the downstream service's own
            // [Authorize]. Swallow the auth failure so the request keeps flowing
            // through the pipeline and simply falls back to IP-based rate limiting.
            opts.Events = new JwtBearerEvents
            {
                OnAuthenticationFailed = ctx =>
                {
                    ctx.NoResult();
                    return Task.CompletedTask;
                }
            };
        });

        services.AddAuthorization();

        // 3. Rate limiting — the ONLY place any rate-limiting logic lives.
        //    Policies are attached to routes by name via "RateLimiterPolicy"
        //    in appsettings.json ReverseProxy:Routes.
        var rl = config.GetSection("RateLimiting");

        // Same config reads (and defaults) the policies below use — limits are unchanged.
        var rejectionSettings = new RateLimitSettings(
            AuthLoginWindow:            TimeSpan.FromSeconds(rl.GetValue("AuthLoginWindowSeconds", 60)),
            DefaultReplenishmentPeriod: TimeSpan.FromSeconds(rl.GetValue("DefaultReplenishSeconds", 10)),
            AuthPasswordResetWindow:    TimeSpan.FromSeconds(rl.GetValue("AuthPasswordResetWindowSeconds", 60)));

        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

            // Applies to every policy and the global limiter: Retry-After (whole seconds)
            // plus the standard JSON envelope, so the frontend can show a real message.
            options.OnRejected = (context, ct) =>
                new ValueTask(RateLimitRejection.WriteAsync(context, rejectionSettings, ct));

            // "auth-login" — Fixed Window, applied to /api/v1/auth/login and
            // /api/v1/auth/register/*. Partitioned by IP since these callers
            // are unauthenticated by definition.
            options.AddPolicy("auth-login", context =>
                RateLimitPartition.GetFixedWindowLimiter(
                    partitionKey: GetIp(context),
                    factory: _ => new FixedWindowRateLimiterOptions
                    {
                        Window        = TimeSpan.FromSeconds(rl.GetValue("AuthLoginWindowSeconds", 60)),
                        PermitLimit   = rl.GetValue("AuthLoginPermitLimit", 5),
                        QueueLimit    = 0
                    }));

            // "auth-password-reset": Fixed Window per IP, applied to forgot-password and
            // reset-password only. Its own bucket, separate from login and register.
            options.AddPolicy("auth-password-reset", context =>
                RateLimitPartition.GetFixedWindowLimiter(
                    partitionKey: GetIp(context),
                    factory: _ => new FixedWindowRateLimiterOptions
                    {
                        Window      = TimeSpan.FromSeconds(rl.GetValue("AuthPasswordResetWindowSeconds", 60)),
                        PermitLimit = rl.GetValue("AuthPasswordResetPermitLimit", 5),
                        QueueLimit  = 0
                    }));

            // "payment-ops": how many payment requests one user may have open at the same time. Per user, so that
            // nobody can use up the places of everyone else. Razorpay itself is protected by the timeouts and the
            // circuit breaker of ParkEase.Payment.
            options.AddPolicy("payment-ops", context =>
                RateLimitPartition.GetConcurrencyLimiter(
                    partitionKey: GetUserOrIp(context),
                    factory: _ => new ConcurrencyLimiterOptions
                    {
                        PermitLimit = rl.GetValue("PaymentConcurrencyPerUser", 3),
                        QueueLimit  = rl.GetValue("PaymentQueuePerUser", 5)
                    }));

            // "public-search": the lot search needs no account and costs a database query, so it gets a lower limit
            // per address than the rest.
            options.AddPolicy("public-search", context =>
                RateLimitPartition.GetSlidingWindowLimiter(
                    partitionKey: GetUserOrIp(context),
                    factory: _ => new SlidingWindowRateLimiterOptions
                    {
                        Window            = TimeSpan.FromSeconds(rl.GetValue("SearchWindowSeconds", 60)),
                        SegmentsPerWindow = 6,
                        PermitLimit       = rl.GetValue("SearchPermitLimit", 60),
                        QueueLimit        = 0
                    }));

            // Global default — Token Bucket, applied to every route that
            // doesn't specify its own RateLimiterPolicy (Spot, Booking,
            // ParkingLot, Vehicle, Notification, and the rest of Auth).
            // Partitioned by authenticated user id, falling back to IP for
            // anonymous callers.
            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
                RateLimitPartition.GetTokenBucketLimiter(
                    partitionKey: GetUserOrIp(context),
                    factory: _ => new TokenBucketRateLimiterOptions
                    {
                        TokenLimit          = rl.GetValue("DefaultTokenLimit", 100),
                        TokensPerPeriod     = rl.GetValue("DefaultTokensPerPeriod", 20),
                        ReplenishmentPeriod = TimeSpan.FromSeconds(rl.GetValue("DefaultReplenishSeconds", 10)),
                        QueueLimit          = 0,
                        AutoReplenishment   = true
                    }));
        });

        return services;
    }

    private static string GetIp(HttpContext context) =>
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown";

    /// <summary>
    /// The user id from the token, or the IP address for anonymous calls. The tokens carry no name claim, so
    /// Identity.Name is always null. The prefixes keep the two kinds of key apart.
    /// </summary>
    private static string GetUserOrIp(HttpContext context)
    {
        // "sub" arrives as NameIdentifier when the JWT handler maps inbound claims.
        var userId = context.User.Identity?.IsAuthenticated == true
            ? context.User.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? context.User.FindFirst("sub")?.Value
            : null;

        return string.IsNullOrEmpty(userId) ? $"ip:{GetIp(context)}" : $"user:{userId}";
    }
}
