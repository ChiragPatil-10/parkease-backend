using System.Text.Json.Serialization;

namespace ParkEase.Auth.Application.DTOs;
 
/// <summary>
/// Returned by login, register, Google sign-in and refresh. The refresh token is not part of the JSON: it goes to the
/// browser as an HttpOnly cookie (RefreshCookie), where no script can read it.
/// </summary>
public sealed record AuthResponse(
    string   AccessToken,
    [property: JsonIgnore] string? RefreshToken,
    DateTime ExpiresAt,
    UserDto  User
);
