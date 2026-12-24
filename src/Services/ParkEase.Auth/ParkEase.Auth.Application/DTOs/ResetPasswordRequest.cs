namespace ParkEase.Auth.Application.DTOs;

public sealed record ResetPasswordRequest(string Token, string NewPassword);
