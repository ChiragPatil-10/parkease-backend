using FluentValidation;
using ParkEase.Spot.Application.DTOs;

namespace ParkEase.Spot.Application.Validators;
public sealed class UpdateSpotPriceRequestValidator : AbstractValidator<UpdateSpotPriceRequest>
{
    public UpdateSpotPriceRequestValidator()
    {
        RuleFor(x => x.PricePerHour).GreaterThanOrEqualTo(0).WithMessage("PricePerHour must be >= 0.");
    }
}