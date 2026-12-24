namespace ParkEase.Auth.Application.DTOs;
 
/// <summary>
/// Returned by both /register and /login.
/// Phase 1: only access token (no refresh token yet).
/// </summary>
public sealed record AuthResponse(
    string   AccessToken,
    string?  RefreshToken, // Phase 3: added (null in Phase 1 responses for backward compat)
    DateTime ExpiresAt,
    UserDto  User
);
