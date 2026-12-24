namespace ParkEase.Booking.Application.DTOs;

/// <summary>
/// Mapped from Vehicle Service's VehicleValidationResponse(VehicleId, DriverId, VehicleType, IsElectric, IsActive).
/// </summary>
public sealed record VehicleValidationDto(
    Guid   VehicleId,
    Guid   DriverId,
    string VehicleType,
    bool   IsElectric,
    bool   IsActive,
    string? PlateNumber = null);
