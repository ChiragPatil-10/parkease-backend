namespace ParkEase.Booking.Application.DTOs;

public sealed record CreateBookingRequest(
    Guid     LotId,
    Guid     SpotId,
    Guid     VehicleId,
    DateTime StartTime,
    decimal  TotalAmount,
    string   IdempotencyKey);
