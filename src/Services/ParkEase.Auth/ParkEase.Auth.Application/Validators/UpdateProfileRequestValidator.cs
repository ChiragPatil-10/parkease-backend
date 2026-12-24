using FluentValidation;
using ParkEase.Auth.Application.DTOs;

namespace ParkEase.Auth.Application.Validators;


public sealed class UpdateProfileRequestValidator : AbstractValidator<UpdateProfileRequest>
{
    public UpdateProfileRequestValidator()
    {
        RuleFor(x => x.FullName)
            .NotEmpty().WithMessage("Full name is required.")
            .MaximumLength(100).WithMessage("Full name must not exceed 100 characters.");

        RuleFor(x => x.Phone)
            .Matches(@"^[0-9+\-\s]{5,20}$").WithMessage("Phone can contain digits, spaces, + or - only.")
            .MaximumLength(20).WithMessage("Phone must not exceed 20 characters.")
            .When(x => !string.IsNullOrEmpty(x.Phone));   // empty string clears the phone

        RuleFor(x => x.ProfilePicUrl)
            .MaximumLength(500)
            // Web addresses only: javascript:, data: and file: are absolute URIs too.
            .Must(uri => Uri.TryCreate(uri, UriKind.Absolute, out var parsed)
                         && (parsed.Scheme == Uri.UriSchemeHttps || parsed.Scheme == Uri.UriSchemeHttp))
            .When(x => !string.IsNullOrEmpty(x.ProfilePicUrl))   // empty string clears the picture
            .WithMessage("Invalid URL format.");
    }
}