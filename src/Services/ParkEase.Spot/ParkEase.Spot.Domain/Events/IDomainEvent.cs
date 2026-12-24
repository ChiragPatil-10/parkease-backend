namespace ParkEase.Spot.Domain.Events;

public interface IDomainEvent { DateTime OccurredAt { get; } }

public interface IEventPublisher
{
    Task PublishAsync<T>(T domainEvent, CancellationToken ct = default) where T : IDomainEvent;
}

public sealed record SpotCreatedEvent(Guid SpotId, Guid LotId, Guid ManagerId, DateTime OccurredAt) : IDomainEvent;
public sealed record SpotReservedEvent(Guid SpotId, Guid LotId, Guid ActorId, DateTime OccurredAt) : IDomainEvent;
public sealed record SpotOccupiedEvent(Guid SpotId, Guid LotId, Guid ActorId, DateTime OccurredAt) : IDomainEvent;
public sealed record SpotReleasedEvent(Guid SpotId, Guid LotId, Guid ActorId, DateTime OccurredAt) : IDomainEvent;
public sealed record SpotDeletedEvent(Guid SpotId, Guid LotId, Guid ManagerId, DateTime OccurredAt) : IDomainEvent;
public sealed record SpotAvailabilityUpdatedEvent(Guid LotId, int AvailableCount, string ChangeType, DateTime OccurredAt) : IDomainEvent;
