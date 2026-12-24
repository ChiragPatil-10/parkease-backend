using ParkEase.Auth.Domain.Interface;

namespace ParkEase.Auth.Domain.Events;

/// <summary>
/// Published from AdminService.ApproveManagerAsync right after ManagerApplication.Approve().
/// Field shape here is load-bearing: ParkEase.Notification.Infrastructure/Events/Contracts/
/// AuthEvents.cs redeclares this identically (namespace + type name + fields) so MassTransit
/// binds to the same exchange. Any drift here must be mirrored there too.
/// </summary>
public sealed record ManagerApplicationApprovedEvent(
    Guid     UserId,
    string   Email,
    string   FullName,
    string   BusinessName,
    DateTime OccurredAt) : IDomainEvent;
