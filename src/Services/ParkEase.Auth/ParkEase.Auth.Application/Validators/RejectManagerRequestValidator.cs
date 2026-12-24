using FluentValidation;
using ParkEase.Auth.Application.DTOs;

namespace ParkEase.Auth.Application.Validators;

public sealed class RejectManagerRequestValidator : AbstractValidator<RejectManagerRequest>
{
    public RejectManagerRequestValidator()
    {
        RuleFor(x => x.Feedback)
            .MaximumLength(500)
            .WithMessage("Feedback must not exceed 500 characters.");
    }
}
