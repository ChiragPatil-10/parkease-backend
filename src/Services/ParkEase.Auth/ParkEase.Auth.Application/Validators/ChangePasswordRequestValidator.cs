using FluentValidation;
using ParkEase.Auth.Application.DTOs;

namespace ParkEase.Auth.Application.Validators;


public sealed class ChangePasswordRequestValidator : AbstractValidator<ChangePasswordRequest>
{
    public ChangePasswordRequestValidator()
    {
        RuleFor(x => x.OldPassword)
            .NotEmpty().WithMessage("Old password is required.");

        RuleFor(x => x.NewPassword)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("New password is required.")
            .MinimumLength(8).WithMessage("New password must be at least 8 characters.")
            .Matches(@"^(?=.*[A-Z])(?=.*[a-z])(?=.*\d).+$")
            .WithMessage("Password must contain uppercase, lowercase, and a digit.")
            .FitsBCrypt()
            .NotEqual(x => x.OldPassword).WithMessage("New password must differ from old password.");
    }
}