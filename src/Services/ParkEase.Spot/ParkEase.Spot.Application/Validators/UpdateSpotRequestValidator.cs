using FluentValidation;
using ParkEase.Spot.Application.DTOs;

namespace ParkEase.Spot.Application.Validators;


public sealed class UpdateSpotRequestValidator : AbstractValidator<UpdateSpotRequest>
{
    public UpdateSpotRequestValidator()
    {
        RuleFor(x => x.PricePerHour).GreaterThanOrEqualTo(0).WithMessage("PricePerHour must be >= 0.");
        RuleFor(x => x.Floor).GreaterThanOrEqualTo(0).WithMessage("Floor must be >= 0.");
    }
}