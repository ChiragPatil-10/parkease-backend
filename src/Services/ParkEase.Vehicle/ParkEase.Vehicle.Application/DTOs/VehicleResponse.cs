namespace ParkEase.Vehicle.Application.DTOs;

public sealed record VehicleResponse(
    Guid     VehicleId,
    Guid     DriverId,
    string   PlateNumber,
    string   VehicleType,
    string   Make,
    string   Model,
    bool     IsElectric,
    bool     IsActive,
    DateTime CreatedAt,
    DateTime UpdatedAt);