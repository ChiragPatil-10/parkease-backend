namespace ParkEase.Auth.Application.Services;

/// <summary>Password reset limits. Bound from configuration section "PasswordReset".</summary>
public sealed class PasswordResetSettings
{
    public int ExpiryMinutes { get; set; } = 30;
    public int MaxPerHour    { get; set; } = 3;
}
