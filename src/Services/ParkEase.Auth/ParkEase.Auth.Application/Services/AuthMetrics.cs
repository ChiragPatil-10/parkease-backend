using System.Diagnostics.Metrics;

namespace ParkEase.Auth.Application.Services;

/// <summary>Collected by ServiceTelemetry (every meter named ParkEase.*).</summary>
public static class AuthMetrics
{
    private static readonly Meter Meter = new("ParkEase.Auth");

    /// <summary>Failed sign-ins, by reason. A sudden rise means someone is guessing passwords.</summary>
    public static readonly Counter<long> LoginsFailed = Meter.CreateCounter<long>("parkease.auth.logins_failed");

    /// <summary>A refresh token that was already exchanged came back: it was probably stolen.</summary>
    public static readonly Counter<long> RefreshTokensReused = Meter.CreateCounter<long>("parkease.auth.refresh_tokens_reused");
}
