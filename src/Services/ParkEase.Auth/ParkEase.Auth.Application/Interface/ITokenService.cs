using ParkEase.Auth.Domain.Entities;

namespace ParkEase.Auth.Application.Interface;

public interface ITokenService
{
    (string AccessToken, DateTime ExpiresAt) GenerateAccessToken(User user);
    string GenerateRefreshToken();
    string HashToken(string rawToken);
    int RefreshTokenExpiryDays { get; }
}