using FluentValidation;
using ParkEase.Vehicle.Application.DTOs;
using ParkEase.Vehicle.Domain;

namespace ParkEase.Vehicle.Application.Validators;

public sealed class CreateVehicleRequestValidator : AbstractValidator<CreateVehicleRequest>
{
    public CreateVehicleRequestValidator()
    {
        // Every bad plate (empty, too long, wrong format) gets the one message.
        RuleFor(x => x.PlateNumber).NotEmpty().WithMessage(PlateNumberFormat.InvalidMessage);
        RuleFor(x => x.PlateNumber).MaximumLength(20).WithMessage(PlateNumberFormat.InvalidMessage);
        RuleFor(x => x.PlateNumber)
            .Must(p => PlateNumberFormat.IsValid(PlateNumberFormat.Normalize(p)))
            .WithMessage(PlateNumberFormat.InvalidMessage);

        RuleFor(x => x.Make).NotEmpty().MaximumLength(50).WithMessage("Make is required and max 50 chars.");
        RuleFor(x => x.Model).NotEmpty().MaximumLength(50).WithMessage("Model is required and max 50 chars.");
    }
}
