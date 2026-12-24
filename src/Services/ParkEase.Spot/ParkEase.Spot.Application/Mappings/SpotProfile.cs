using AutoMapper;
using ParkEase.Spot.Application.DTOs;
using ParkEase.Spot.Domain.Entities;

namespace ParkEase.Spot.Application.Mappings;

public sealed class SpotProfile : Profile
{
    public SpotProfile()
    {
        CreateMap<ParkingSpot, SpotResponse>()
            .ForCtorParam(nameof(SpotResponse.SpotType),    opt => opt.MapFrom(s => s.SpotType.ToString()))
            .ForCtorParam(nameof(SpotResponse.VehicleType), opt => opt.MapFrom(s => s.VehicleType.ToString()))
            .ForCtorParam(nameof(SpotResponse.Status),      opt => opt.MapFrom(s => s.Status.ToString()));
    }
}
