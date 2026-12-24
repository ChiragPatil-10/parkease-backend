namespace ParkEase.Auth.Application.DTOs;
 

public sealed record UserDto(
    Guid   UserId,
    string FullName,
    string Email,
    string Role,
    string? ProfilePicUrl = null,
    string? Phone = null
);