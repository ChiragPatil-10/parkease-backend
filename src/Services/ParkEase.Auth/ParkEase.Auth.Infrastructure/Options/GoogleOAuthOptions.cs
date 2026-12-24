namespace ParkEase.Auth.Infrastructure.Options;

public sealed class GoogleOAuthOptions
{
    public string ClientId     { get; init; } = string.Empty;
    public string ClientSecret { get; init; } = string.Empty;
    public string RedirectUri  { get; init; } = string.Empty;
}