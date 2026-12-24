using ParkEase.Auth.Domain.Interface;

namespace ParkEase.Auth.Domain.Events;

/// <summary>
/// Published from AuthService.RegisterDriverAsync / RegisterManagerAsync right after
/// the User is created — fires immediately for both roles, even though a Manager
/// account remains pending (IsActive = false) until admin approval. Welcome email.
/// Mirrored identically in ParkEase.Notification.Infrastructure/Events/Contracts/
/// AuthEvents.cs.
/// </summary>
public sealed record UserRegisteredEvent(
    Guid     UserId,
    string   Email,
    string   FullName,
    string   Role,
    DateTime OccurredAt) : IDomainEvent;
