namespace ParkEase.Auth.Application.DTOs;

public sealed record UserContactDto(Guid UserId, string Email, string FullName);
