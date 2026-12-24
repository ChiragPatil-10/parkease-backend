namespace ParkEase.ParkingLot.Application.DTOs;

// NOTE: Latitude & Longitude are intentionally ABSENT.
// The backend resolves them from Address via Nominatim (OpenStreetMap).
// The manager only provides a human-readable address.
public sealed record CreateLotRequest(
    string   Name,
    string   Address,         // "123 MG Road, Bangalore, India"
    string   City,
    int      TotalSpots,
    decimal  MinPricePerHour,
    decimal  MaxPricePerHour,
    TimeOnly OpenTime,
    TimeOnly CloseTime,
    string?  Description = null
);
