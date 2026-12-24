using ParkEase.Spot.Domain.Enums;

namespace ParkEase.Spot.Application.DTOs;

public sealed record SpotResponse(
    Guid        SpotId,
    Guid        LotId,
    Guid        ManagerId,
    string      SpotNumber,
    int         Floor,
    string      SpotType,
    string      VehicleType,
    string      Status,
    bool        IsHandicapped,
    bool        IsEvCharging,
    decimal     PricePerHour,
    DateTime    CreatedAt,
    DateTime    UpdatedAt);