using ParkEase.Vehicle.Domain.Enums;

namespace ParkEase.Vehicle.Application.DTOs;

public sealed record CreateVehicleRequest(
    string      PlateNumber,
    VehicleType VehicleType,
    string      Make,
    string      Model,
    bool        IsElectric = false);