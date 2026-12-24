namespace ParkEase.Auth.Infrastructure.Options;

public sealed class JwtOptions
{
    public string Secret                  { get; init; } = string.Empty;
    public string Issuer                  { get; init; } = "ParkEase.Auth";
    public string Audience                { get; init; } = "ParkEase";
    public int    AccessTokenExpiryMinutes { get; init; } = 60;
    public int    RefreshTokenExpiryDays  { get; init; } = 30;
}