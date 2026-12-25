using System.Text;
using FluentValidation;

namespace ParkEase.Auth.Application.Validators;

public static class PasswordRules
{
    /// <summary>BCrypt silently ignores everything after 72 bytes, so a longer password would promise too much.</summary>
    public const int MaxBytes = 72;

    public static IRuleBuilderOptions<T, string> FitsBCrypt<T>(this IRuleBuilder<T, string> rule)
        => rule.Must(p => p is null || Encoding.UTF8.GetByteCount(p) <= MaxBytes)
               .WithMessage("Password must be at most 72 characters.");
}
