using ParkEase.ParkingLot.Domain.Enums;
 
namespace ParkEase.ParkingLot.Application.DTOs;

public sealed record SearchLotsRequest(
    string   City,
    decimal? MinPrice    = null,
    decimal? MaxPrice    = null,
    int      Page        = 1,
    int      PageSize    = 10
);