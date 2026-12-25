namespace ParkEase.Auth.Application.Services;

/// <summary>Configuration section "LoginProtection".</summary>
public sealed class LoginProtectionSettings
{
    public int MaxFailures   { get; set; } = 10;
    public int WindowMinutes { get; set; } = 15;
}

/// <summary>Mapped to HTTP 429 with Retry-After.</summary>
public sealed class TooManyLoginAttemptsException(TimeSpan retryAfter)
    : Exception("Too many failed sign-in attempts for this email. Try again later or reset your password.")
{
    public TimeSpan RetryAfter { get; } = retryAfter;
}
