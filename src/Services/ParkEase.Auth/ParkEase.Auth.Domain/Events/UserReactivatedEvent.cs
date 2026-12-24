using ParkEase.Auth.Domain.Interface;

namespace ParkEase.Auth.Domain.Events;

/// <summary>
/// Published from AdminService.ReactivateUserAsync. Mirrored identically in
/// ParkEase.Notification.Infrastructure/Events/Contracts/AuthEvents.cs.
/// </summary>
public sealed record UserReactivatedEvent(
    Guid     UserId,
    string   Email,
    string   FullName,
    DateTime OccurredAt) : IDomainEvent;
