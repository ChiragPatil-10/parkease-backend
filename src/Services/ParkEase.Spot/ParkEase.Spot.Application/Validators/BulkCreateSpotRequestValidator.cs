using FluentValidation;
using ParkEase.Spot.Application.DTOs;

namespace ParkEase.Spot.Application.Validators;

public sealed class BulkCreateSpotRequestValidator : AbstractValidator<BulkCreateSpotRequest>
{
    /// <summary>One request is one transaction; a larger lot is sent in parts.</summary>
    public const int MaxSpots = 200;

    public BulkCreateSpotRequestValidator()
    {
        RuleFor(x => x.LotId).NotEmpty().WithMessage("LotId is required.");
        RuleFor(x => x.Spots).NotEmpty().WithMessage("Spots list must not be empty.");
        RuleFor(x => x.Spots).Must(s => s is null || s.Count() <= MaxSpots)
            .WithMessage($"At most {MaxSpots} spots can be created at once.");
        RuleForEach(x => x.Spots).ChildRules(spot =>
        {
            spot.RuleFor(s => s.SpotNumber).NotEmpty().MaximumLength(20);
            spot.RuleFor(s => s.PricePerHour).GreaterThan(0).WithMessage("Price per hour must be greater than 0.");
            spot.RuleFor(s => s.Floor).GreaterThanOrEqualTo(0);
        });
    }
}