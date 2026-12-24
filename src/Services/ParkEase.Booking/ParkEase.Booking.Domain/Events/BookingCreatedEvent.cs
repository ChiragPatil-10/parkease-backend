using ParkEase.Booking.Domain.Enums;

namespace ParkEase.Booking.Domain.Events;

public sealed record BookingCreatedEvent(
    Guid        BookingId,
    Guid        DriverId,
    Guid        LotId,
    Guid        SpotId,
    VehicleType VehicleType,
    decimal     TotalAmount,
    DateTime    OccurredAt,
    string?     LotName    = null,
    string?     SpotNumber = null) : IDomainEvent;
