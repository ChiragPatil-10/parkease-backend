namespace ParkEase.Auth.Application.Interface;

public interface IGoogleOAuthService
{
    Task<(string Email, string OAuthId, string FullName)> GetUserInfoAsync(
        string code, CancellationToken ct);
}