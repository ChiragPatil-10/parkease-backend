using ParkEase.Spot.Domain.Enums;

namespace ParkEase.Spot.Application.DTOs;

public sealed record UpdateSpotRequest(
    SpotType    SpotType,
    VehicleType VehicleType,
    bool        IsEvCharging,
    bool        IsHandicapped,
    decimal     PricePerHour,
    int         Floor);
    