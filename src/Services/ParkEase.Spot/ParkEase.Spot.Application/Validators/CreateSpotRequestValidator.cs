using FluentValidation;
using ParkEase.Spot.Application.DTOs;

namespace ParkEase.Spot.Application.Validators;

public sealed class CreateSpotRequestValidator : AbstractValidator<CreateSpotRequest>
{
    public CreateSpotRequestValidator()
    {
        RuleFor(x => x.LotId).NotEmpty().WithMessage("LotId is required.");
        RuleFor(x => x.SpotNumber).NotEmpty().MaximumLength(20).WithMessage("SpotNumber is required and max 20 chars.");
        RuleFor(x => x.PricePerHour).GreaterThan(0).WithMessage("Price per hour must be greater than 0.");
        RuleFor(x => x.Floor).GreaterThanOrEqualTo(0).WithMessage("Floor must be >= 0.");
    }
}

