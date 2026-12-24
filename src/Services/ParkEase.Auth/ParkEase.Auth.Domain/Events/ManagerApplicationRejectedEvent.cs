using ParkEase.Auth.Domain.Interface;

namespace ParkEase.Auth.Domain.Events;

/// <summary>
/// Published from AdminService.RejectManagerAsync right after ManagerApplication.Reject().
/// Mirrored identically in ParkEase.Notification.Infrastructure/Events/Contracts/AuthEvents.cs.
/// </summary>
public sealed record ManagerApplicationRejectedEvent(
    Guid     UserId,
    string   Email,
    string   FullName,
    string   BusinessName,
    DateTime OccurredAt,
    string?  Feedback = null) : IDomainEvent;
