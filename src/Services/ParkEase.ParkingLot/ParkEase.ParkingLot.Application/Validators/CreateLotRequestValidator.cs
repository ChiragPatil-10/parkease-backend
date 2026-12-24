using FluentValidation;
using ParkEase.ParkingLot.Application.DTOs;
using ParkEase.ParkingLot.Domain.Entities;

namespace ParkEase.ParkingLot.Application.Validators;

public sealed class CreateLotRequestValidator : AbstractValidator<CreateLotRequest>
{
    public CreateLotRequestValidator()
    {
        RuleFor(x => x.Name)
            .NotEmpty().WithMessage("Name is required.")
            .MaximumLength(200).WithMessage("Name must not exceed 200 characters.");

        // Address is geocoded by Nominatim — encourage enough detail for a good result
        RuleFor(x => x.Address)
            .NotEmpty().WithMessage("Address is required.")
            .MinimumLength(10).WithMessage("Please provide a more detailed address.")
            .MaximumLength(500).WithMessage("Address must not exceed 500 characters.");

        RuleFor(x => x.City)
            .NotEmpty().WithMessage("City is required.")
            .MaximumLength(100).WithMessage("City must not exceed 100 characters.");

        RuleFor(x => x.TotalSpots)
            .GreaterThan(0).WithMessage("Total spots must be greater than 0.");

        RuleFor(x => x.MinPricePerHour)
            .GreaterThan(0).WithMessage("Min price must be greater than 0.");

        RuleFor(x => x.MaxPricePerHour)
            .GreaterThanOrEqualTo(x => x.MinPricePerHour)
            .WithMessage("Max price must be >= min price.");

        // A closing time before the opening time is an overnight lot, for example 18:00 to 06:00.
        RuleFor(x => x.CloseTime)
            .NotEqual(x => x.OpenTime)
            .WithMessage(ParkingLotEntity.SameTimesMessage);

        RuleFor(x => x.Description)
            .MaximumLength(1000).WithMessage("Description must not exceed 1000 characters.")
            .When(x => x.Description is not null);
    }
}
