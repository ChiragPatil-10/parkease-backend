namespace ParkEase.Booking.Domain.Events;

public sealed record BookingNoShowEvent(
    Guid     BookingId,
    DateTime OccurredAt) : IDomainEvent;
