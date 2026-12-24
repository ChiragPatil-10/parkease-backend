using FluentValidation;
using ParkEase.ParkingLot.Application.DTOs;
 
namespace ParkEase.ParkingLot.Application.Validators;

public sealed class NearbyLotsRequestValidator : AbstractValidator<NearbyLotsRequest>
{
    public NearbyLotsRequestValidator()
    {
        RuleFor(x => x.Latitude)
            .InclusiveBetween(-90, 90).WithMessage("Latitude must be between -90 and 90.");
 
        RuleFor(x => x.Longitude)
            .InclusiveBetween(-180, 180).WithMessage("Longitude must be between -180 and 180.");
 
        RuleFor(x => x.RadiusKm)
            .InclusiveBetween(0.1, 100).WithMessage("Radius must be between 0.1 and 100 km.");
    }
}