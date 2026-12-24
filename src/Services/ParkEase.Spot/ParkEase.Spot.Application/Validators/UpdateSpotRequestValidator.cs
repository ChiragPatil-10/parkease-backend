using FluentValidation;
using ParkEase.Spot.Application.DTOs;

namespace ParkEase.Spot.Application.Validators;


public sealed class UpdateSpotRequestValidator : AbstractValidator<UpdateSpotRequest>
{
    public UpdateSpotRequestValidator()
    {
        RuleFor(x => x.PricePerHour).GreaterThan(0).WithMessage("Price per hour must be greater than 0.");
        RuleFor(x => x.Floor).GreaterThanOrEqualTo(0).WithMessage("Floor must be >= 0.");
    }
}