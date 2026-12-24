using ParkEase.ParkingLot.Application.DTOs;

namespace ParkEase.ParkingLot.Application.Interfaces;

/// <summary>
/// Converts a free-text address into latitude / longitude using
/// the OpenStreetMap Nominatim geocoding API.
/// </summary>
public interface INominatimService
{
    /// <param name="address">Human-readable address, e.g. "MG Road, Bangalore, India"</param>
    /// <returns>Geocoded coordinates, or null if the address was not found.</returns>
    Task<GeocodeResult?> GeocodeAsync(string address, CancellationToken ct = default);
}
