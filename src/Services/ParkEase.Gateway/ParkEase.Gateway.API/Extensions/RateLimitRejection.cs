using System.Globalization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

namespace ParkEase.Gateway.API.Extensions;

/// <summary>
/// Shapes the Gateway's 429 so the frontend can read it: a Retry-After header in whole
/// seconds and the standard ApiResponse envelope as JSON. Pure helpers plus one writer,
/// so the logic can be tested without running the Gateway.
/// </summary>
public static class RateLimitRejection
{
    public const string Message = "Too many requests. Please try again later.";

    /// <summary>The exact body written on every 429 (same envelope as the services).</summary>
    public const string Body =
        "{\"success\":false,\"message\":\"" + Message + "\",\"data\":null,\"errors\":null}";

    /// <summary>
    /// Whole seconds for Retry-After: the lease's own RetryAfter when the limiter gave one,
    /// otherwise the fallback (the policy's window or replenishment period). Rounded up, never below 1.
    /// </summary>
    public static int RetryAfterSeconds(TimeSpan? leaseRetryAfter, TimeSpan? fallback)
    {
        var value = leaseRetryAfter is { } r && r > TimeSpan.Zero ? r
                  : fallback is { } f && f > TimeSpan.Zero ? f
                  : TimeSpan.Zero;

        var seconds = Math.Ceiling(value.TotalSeconds);
        return seconds < 1 ? 1 : seconds > int.MaxValue ? int.MaxValue : (int)seconds;
    }

    /// <summary>The window/period of the policy that guards this request, used when the lease has no RetryAfter.</summary>
    public static TimeSpan? FallbackFor(string? policyName, RateLimitSettings settings) => policyName switch
    {
        "auth-login"  => settings.AuthLoginWindow,
        "auth-password-reset" => settings.AuthPasswordResetWindow,
        "payment-ops" => null,                      // concurrency limiter: no window -> minimum of 1s
        _             => settings.DefaultReplenishmentPeriod,
    };

    public static async Task WriteAsync(OnRejectedContext context, RateLimitSettings settings, CancellationToken ct)
    {
        var http = context.HttpContext;
        if (http.Response.HasStarted)
            return;

        TimeSpan? leaseRetryAfter = context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter)
            ? retryAfter
            : null;

        var policyName = http.GetEndpoint()?.Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName;
        var seconds    = RetryAfterSeconds(leaseRetryAfter, FallbackFor(policyName, settings));

        http.Response.StatusCode  = StatusCodes.Status429TooManyRequests;
        http.Response.ContentType = "application/json; charset=utf-8";
        http.Response.Headers.RetryAfter = seconds.ToString(CultureInfo.InvariantCulture);

        await http.Response.WriteAsync(Body, ct);
    }
}

/// <summary>The configured periods the 429 fallback needs (read once from RateLimiting:*).</summary>
public sealed record RateLimitSettings(
    TimeSpan AuthLoginWindow,
    TimeSpan DefaultReplenishmentPeriod,
    TimeSpan AuthPasswordResetWindow = default);
