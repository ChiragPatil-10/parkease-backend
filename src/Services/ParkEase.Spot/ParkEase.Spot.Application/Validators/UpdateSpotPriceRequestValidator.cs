using FluentValidation;
using ParkEase.Spot.Application.DTOs;

namespace ParkEase.Spot.Application.Validators;
public sealed class UpdateSpotPriceRequestValidator : AbstractValidator<UpdateSpotPriceRequest>
{
    public UpdateSpotPriceRequestValidator()
    {
        RuleFor(x => x.PricePerHour).GreaterThan(0).WithMessage("Price per hour must be greater than 0.");
    }
}