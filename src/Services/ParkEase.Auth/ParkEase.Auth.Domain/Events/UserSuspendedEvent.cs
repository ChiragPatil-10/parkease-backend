using ParkEase.Auth.Domain.Interface;

namespace ParkEase.Auth.Domain.Events;

/// <summary>
/// Published from AdminService.SuspendUserAsync. Security alert — no action needed
/// from the user. Mirrored identically in ParkEase.Notification.Infrastructure/
/// Events/Contracts/AuthEvents.cs.
/// </summary>
public sealed record UserSuspendedEvent(
    Guid     UserId,
    string   Email,
    string   FullName,
    DateTime OccurredAt) : IDomainEvent;
