namespace ParkEase.ParkingLot.Application.DTOs;

/// <summary>
/// Coordinates resolved from a free-text address via Nominatim.
/// </summary>
public sealed record GeocodeResult(
    double  Latitude,
    double  Longitude,
    string  DisplayName    // full formatted address returned by Nominatim
);
