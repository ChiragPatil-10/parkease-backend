using ParkEase.Auth.Domain.Interface;

namespace ParkEase.Auth.Domain.Events;

/// <summary>
/// Published from AuthService.ChangePasswordAsync after User.ChangePassword(). Security
/// alert — informational only. Mirrored identically in ParkEase.Notification.Infrastructure/
/// Events/Contracts/AuthEvents.cs.
/// </summary>
public sealed record PasswordChangedEvent(
    Guid     UserId,
    string   Email,
    string   FullName,
    DateTime OccurredAt) : IDomainEvent;
