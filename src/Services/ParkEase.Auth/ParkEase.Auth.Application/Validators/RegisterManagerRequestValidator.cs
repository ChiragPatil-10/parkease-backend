using FluentValidation;
using ParkEase.Auth.Application.DTOs;

namespace ParkEase.Auth.Application.Validators;

public sealed class RegisterManagerRequestValidator : AbstractValidator<RegisterManagerRequest>
{
    public RegisterManagerRequestValidator()
    {
        RuleFor(x => x.FullName)
            .NotEmpty().WithMessage("Full name is required.")
            .MaximumLength(100).WithMessage("Full name must not exceed 100 characters.");

        RuleFor(x => x.Email)
            .NotEmpty().WithMessage("Email is required.")
            .EmailAddress().WithMessage("A valid email address is required.")
            .MaximumLength(200).WithMessage("Email must not exceed 200 characters.");

        RuleFor(x => x.Password)
             .Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("Password is required.")
            .MinimumLength(8).WithMessage("Password must be at least 8 characters.")
            .Matches(@"^(?=.*[A-Z])(?=.*[a-z])(?=.*\d).+$")
            .WithMessage("Password must contain uppercase, lowercase, and a digit.")
            .FitsBCrypt();

        RuleFor(x => x.Phone)
            .Matches(@"^[0-9+\-\s]{5,20}$").WithMessage("Phone can contain digits, spaces, + or - only.")
            .MaximumLength(20).WithMessage("Phone must not exceed 20 characters.")
            .When(x => x.Phone is not null);

        RuleFor(x => x.BusinessName)
            .NotEmpty().WithMessage("Business name is required.")
            .MaximumLength(200).WithMessage("Business name must not exceed 200 characters.");

        RuleFor(x => x.ParkingAddress)
            .NotEmpty().WithMessage("Parking address is required.")
            .MaximumLength(500).WithMessage("Parking address must not exceed 500 characters.");
    }
}