using ParkEase.Auth.Domain.Interface;

namespace ParkEase.Auth.Application.Interface;

/// <summary>
/// Constrained to IDomainEvent (matching ParkingLot's IEventPublisher, not Payment's
/// unconstrained variant) — Auth only ever publishes its own domain events, never
/// mirrored saga messages owned by another service.
/// </summary>
public interface IEventPublisher
{
    Task PublishAsync<T>(T domainEvent, CancellationToken ct = default) where T : IDomainEvent;
}
