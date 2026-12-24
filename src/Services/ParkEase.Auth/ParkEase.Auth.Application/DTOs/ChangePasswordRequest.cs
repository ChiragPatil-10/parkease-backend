namespace ParkEase.Auth.Application.DTOs;


public sealed record ChangePasswordRequest(
    string OldPassword,
    string NewPassword
);