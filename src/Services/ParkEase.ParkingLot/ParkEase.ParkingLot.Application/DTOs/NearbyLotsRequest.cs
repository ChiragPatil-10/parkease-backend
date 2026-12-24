
using ParkEase.ParkingLot.Domain.Enums;
 
namespace ParkEase.ParkingLot.Application.DTOs;

public sealed record NearbyLotsRequest(
    double   Latitude,
    double   Longitude,
    double   RadiusKm    = 5.0,
    decimal? MinPrice    = null,
    decimal? MaxPrice    = null
);