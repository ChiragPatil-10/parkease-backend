namespace ParkEase.Booking.Domain.Events;

public sealed record BookingConfirmedEvent(
    Guid     BookingId,
    DateTime OccurredAt) : IDomainEvent;
