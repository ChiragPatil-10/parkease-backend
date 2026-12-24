namespace ParkEase.Booking.Application.DTOs;

/// <summary>
/// Mirrors Spot Service's SpotResponse shape (the fields Booking Service cares about).
/// </summary>
public sealed record SpotDto(
    Guid    SpotId,
    Guid    LotId,
    Guid    ManagerId,
    string  SpotNumber,
    int     Floor,
    string  SpotType,
    string  VehicleType,
    string  Status,
    bool    IsHandicapped,
    bool    IsEvCharging,
    decimal PricePerHour,
    DateTime CreatedAt,
    DateTime UpdatedAt);
