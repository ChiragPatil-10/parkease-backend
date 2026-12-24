namespace ParkEase.Auth.Application.DTOs;

public sealed record ManagerApplicationDto(
    Guid   ApplicationId,
    Guid   UserId,
    string FullName,
    string Email,
    string Phone,
    string BusinessName,
    string ParkingAddress,
    string Status,
    DateTime CreatedAt,
    string?  Feedback = null
);