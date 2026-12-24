using FluentValidation;
using ParkEase.Booking.Application.DTOs;

namespace ParkEase.Booking.Application.Validators;

public sealed class CreateBookingRequestValidator : AbstractValidator<CreateBookingRequest>
{
    public CreateBookingRequestValidator()
    {
        RuleFor(x => x.LotId).NotEmpty().WithMessage("LotId is required.");
        RuleFor(x => x.SpotId).NotEmpty().WithMessage("SpotId is required.");
        RuleFor(x => x.VehicleId).NotEmpty().WithMessage("VehicleId is required.");
        RuleFor(x => x.StartTime).NotEqual(default(DateTime)).WithMessage("StartTime is required.");
        RuleFor(x => x.TotalAmount).GreaterThanOrEqualTo(0).WithMessage("TotalAmount cannot be negative.");
        RuleFor(x => x.IdempotencyKey).NotEmpty().MaximumLength(100)
            .WithMessage("IdempotencyKey is required and max 100 chars.");
    }
}
