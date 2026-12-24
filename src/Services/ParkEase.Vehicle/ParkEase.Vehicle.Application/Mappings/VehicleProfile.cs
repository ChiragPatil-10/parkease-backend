using AutoMapper;
using ParkEase.Vehicle.Application.DTOs;
using ParkEase.Vehicle.Domain.Entities;

namespace ParkEase.Vehicle.Application.Mappings;

public sealed class VehicleProfile : Profile
{
    public VehicleProfile()
    {
        CreateMap<VehicleEntity, VehicleResponse>()
            .ForCtorParam(nameof(VehicleResponse.VehicleType), opt => opt.MapFrom(v => v.VehicleType.ToString()));

        CreateMap<VehicleEntity, VehicleValidationResponse>()
            .ForCtorParam(nameof(VehicleValidationResponse.VehicleType), opt => opt.MapFrom(v => v.VehicleType.ToString()));
    }
}
