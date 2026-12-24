namespace ParkEase.Auth.Domain.Interface;

// ── Base marker interface ─────────────────────────────────────────────────
// Mirrors the IDomainEvent pattern already used by Payment/Booking/ParkingLot/
// Vehicle. Added here because Auth previously had no event-publishing story at
// all — see ParkEase.Auth.Infrastructure/Events/RabbitMqEventPublisher.cs and
// ParkEase.Auth.Application/Interfaces/IEventPublisher.cs, wired in as part of
// building ParkEase.Notification (see build spec §3).

public interface IDomainEvent
{
    DateTime OccurredAt { get; }
}