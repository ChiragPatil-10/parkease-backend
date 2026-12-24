using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using ParkEase.Auth.Application.Interface;
using ParkEase.Auth.Domain.Entities;
using ParkEase.Auth.Infrastructure.Options;

namespace ParkEase.Auth.Infrastructure.Services;

public sealed class TokenService : ITokenService
{
    private readonly JwtOptions _opts;
    public int RefreshTokenExpiryDays => _opts.RefreshTokenExpiryDays;

    public TokenService(IOptions<JwtOptions> opts) => _opts = opts.Value;

    public (string AccessToken, DateTime ExpiresAt) GenerateAccessToken(User user)
    {
        var key      = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_opts.Secret));
        var creds    = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        var expiresAt = DateTime.UtcNow.AddMinutes(_opts.AccessTokenExpiryMinutes);

        var claims = new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub,   user.UserId.ToString()),
            new Claim(JwtRegisteredClaimNames.Email, user.Email),
            new Claim(ClaimTypes.Role,               user.Role.ToString()),
            new Claim(JwtRegisteredClaimNames.Jti,   Guid.NewGuid().ToString()),
            new Claim("full_name",                   user.FullName)
        };

        var jwt = new JwtSecurityToken(
            issuer:             _opts.Issuer,
            audience:           _opts.Audience,
            claims:             claims,
            notBefore:          DateTime.UtcNow,
            expires:            expiresAt,
            signingCredentials: creds);

        return (new JwtSecurityTokenHandler().WriteToken(jwt), expiresAt);
    }

    public string GenerateRefreshToken()
    {
        var bytes = new byte[64];
        using var rng = RandomNumberGenerator.Create();
        rng.GetBytes(bytes);
        return Convert.ToBase64String(bytes);
    }

    public string HashToken(string input)
    {
        using var sha256 = SHA256.Create();
        return Convert.ToBase64String(
            sha256.ComputeHash(Encoding.UTF8.GetBytes(input)));
    }
}