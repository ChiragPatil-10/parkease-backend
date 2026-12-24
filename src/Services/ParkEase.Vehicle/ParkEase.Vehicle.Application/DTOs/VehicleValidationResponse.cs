namespace ParkEase.Vehicle.Application.DTOs;

public sealed record VehicleValidationResponse(
    Guid   VehicleId,
    Guid   DriverId,
    string VehicleType,
    bool   IsElectric,
    bool   IsActive,
    string PlateNumber);