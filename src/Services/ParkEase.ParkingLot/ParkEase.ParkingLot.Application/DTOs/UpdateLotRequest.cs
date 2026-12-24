namespace ParkEase.ParkingLot.Application.DTOs;

// Latitude/Longitude are intentionally absent — if the address changes,
// the service re-geocodes it automatically via Nominatim.
public sealed record UpdateLotRequest(
    string   Name,
    string   Address,
    string   City,
    int?     TotalSpots,      // optional: a plan. The real number comes from the spots that are added.
    decimal  MinPricePerHour,
    decimal  MaxPricePerHour,
    TimeOnly OpenTime,
    TimeOnly CloseTime,
    string?  Description = null
);
