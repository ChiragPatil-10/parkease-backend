using ParkEase.Vehicle.Domain.Events;

namespace ParkEase.Vehicle.Application.Interfaces;

public interface IEventPublisher
{
    Task PublishAsync<T>(T domainEvent, CancellationToken ct = default) where T : IDomainEvent;
}
