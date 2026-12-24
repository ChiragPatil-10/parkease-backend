namespace ParkEase.ParkingLot.Domain.Events;

// ── Base marker interface ─────────────────────────────────────────────────

public interface IDomainEvent
{
    DateTime OccurredAt { get; }
}

// ── Publisher abstraction ─────────────────────────────────────────────────

public interface IEventPublisher
{
    Task PublishAsync<T>(T domainEvent, CancellationToken ct = default) where T : IDomainEvent;
}

// ── Concrete events ───────────────────────────────────────────────────────

public sealed record LotApprovedEvent(
    Guid     LotId,
    Guid     ManagerId,
    string   LotName,
    DateTime OccurredAt) : IDomainEvent;

public sealed record LotRejectedEvent(
    Guid     LotId,
    Guid     ManagerId,
    string   LotName,
    string?  Feedback,
    DateTime OccurredAt) : IDomainEvent;

public sealed record LotAvailabilityUpdatedEvent(
    Guid     LotId,
    int      AvailableSpots,
    int      TotalSpots,
    string   ChangeType,   // "DECREMENT" | "INCREMENT" | "TOTAL" (only the number of spots changed)
    DateTime OccurredAt) : IDomainEvent;