using System.Text.Json.Serialization;
using ParkEase.Vehicle.Domain.Enums;

namespace ParkEase.Vehicle.Application.DTOs;

public sealed record CreateVehicleRequest(
    string      PlateNumber,
    // Accepts the name ("FourWheeler"), as every response returns it, and still the number.
    [property: JsonConverter(typeof(JsonStringEnumConverter))]
    VehicleType VehicleType,
    string      Make,
    string      Model,
    bool        IsElectric = false);