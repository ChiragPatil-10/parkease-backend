using ParkEase.Spot.Domain.Enums;

namespace ParkEase.Spot.Application.DTOs;

// ── Requests ──────────────────────────────────────────────────────────────────

public sealed record CreateSpotRequest(
    Guid        LotId,
    string      SpotNumber,
    int         Floor,
    SpotType    SpotType,
    VehicleType VehicleType,
    bool        IsEvCharging,
    bool        IsHandicapped,
    decimal     PricePerHour);

