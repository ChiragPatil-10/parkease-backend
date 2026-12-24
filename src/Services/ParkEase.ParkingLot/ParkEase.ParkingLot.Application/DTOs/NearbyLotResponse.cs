namespace ParkEase.ParkingLot.Application.DTOs;

public sealed record NearbyLotResponse(
    Guid            LotId,
    string          Name,
    string          Address,
    string          City,
    double          Latitude,
    double          Longitude,
    int             AvailableSpots,
    decimal         MinPricePerHour,
    decimal         MaxPricePerHour,
    bool            IsOpen,
    double          DistanceKm
);
