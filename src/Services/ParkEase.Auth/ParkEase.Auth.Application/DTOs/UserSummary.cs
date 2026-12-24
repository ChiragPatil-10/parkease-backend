namespace ParkEase.Auth.Application.DTOs;

public sealed record UserSummaryDto(
    Guid    UserId,
    string  FullName,
    string  Email,
    string  Role,
    bool    IsActive,
    DateTime CreatedAt,
    string  Status       // Active | PendingApproval | Rejected | Suspended — see UserStatuses
);
