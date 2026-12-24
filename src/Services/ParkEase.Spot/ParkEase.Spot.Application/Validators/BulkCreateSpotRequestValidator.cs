using FluentValidation;
using ParkEase.Spot.Application.DTOs;

namespace ParkEase.Spot.Application.Validators;

public sealed class BulkCreateSpotRequestValidator : AbstractValidator<BulkCreateSpotRequest>
{
    public BulkCreateSpotRequestValidator()
    {
        RuleFor(x => x.LotId).NotEmpty().WithMessage("LotId is required.");
        RuleFor(x => x.Spots).NotEmpty().WithMessage("Spots list must not be empty.");
        RuleForEach(x => x.Spots).ChildRules(spot =>
        {
            spot.RuleFor(s => s.SpotNumber).NotEmpty().MaximumLength(20);
            spot.RuleFor(s => s.PricePerHour).GreaterThanOrEqualTo(0);
            spot.RuleFor(s => s.Floor).GreaterThanOrEqualTo(0);
        });
    }
}