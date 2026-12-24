using AutoMapper;
using ParkEase.ParkingLot.Application.DTOs;
using ParkEase.ParkingLot.Domain.Entities;

namespace ParkEase.ParkingLot.Application.Mappings;

public sealed class ParkingLotProfile : Profile
{
    public ParkingLotProfile()
    {
        // ManagerName is only ever filled by the admin list endpoints (see ParkingLotService),
        // so it is null for every mapped response. ApprovalStatus enum -> string by name.
        CreateMap<ParkingLotEntity, LotResponse>()
            .ForCtorParam(nameof(LotResponse.ManagerName), opt => opt.MapFrom(_ => (string?)null));

        // NearbyLotResponse is a positional record — DistanceKm has no matching
        // source property on ParkingLotEntity. It is computed in the service layer
        // after Haversine runs, so we tell AutoMapper to ignore it via ForCtorParam.
        CreateMap<ParkingLotEntity, NearbyLotResponse>()
            .ForCtorParam(nameof(NearbyLotResponse.DistanceKm), opt => opt.MapFrom(_ => 0.0));
    }
}
