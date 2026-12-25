using FluentValidation;
using ParkEase.Auth.Application.DTOs;

namespace ParkEase.Auth.Application.Validators;

public sealed class ResetPasswordRequestValidator : AbstractValidator<ResetPasswordRequest>
{
    public ResetPasswordRequestValidator()
    {
        RuleFor(x => x.Token)
            .NotEmpty().WithMessage("Token is required.");

        // Same rules and messages as ChangePasswordRequestValidator, without the
        // "must differ from old password" rule (a reset does not compare with the old one).
        RuleFor(x => x.NewPassword)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("New password is required.")
            .MinimumLength(8).WithMessage("New password must be at least 8 characters.")
            .Matches(@"^(?=.*[A-Z])(?=.*[a-z])(?=.*\d).+$")
            .WithMessage("Password must contain uppercase, lowercase, and a digit.")
            .FitsBCrypt();
    }
}
