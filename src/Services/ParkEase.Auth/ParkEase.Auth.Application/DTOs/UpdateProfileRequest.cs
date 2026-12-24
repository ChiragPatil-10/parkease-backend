
namespace ParkEase.Auth.Application.DTOs;

public sealed record UpdateProfileRequest(
    string  FullName,
    string? Phone,
    string? ProfilePicUrl
);