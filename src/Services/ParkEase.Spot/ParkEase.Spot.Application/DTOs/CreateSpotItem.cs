using ParkEase.Spot.Domain.Enums;

namespace ParkEase.Spot.Application.DTOs;

public sealed record CreateSpotItem(
    string      SpotNumber,
    int         Floor,
    SpotType    SpotType,
    VehicleType VehicleType,
    bool        IsEvCharging,
    bool        IsHandicapped,
    decimal     PricePerHour);