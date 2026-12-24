namespace ParkEase.Auth.Application.Interface;

public interface IPasswordResetService
{
    /// <summary>
    /// Always completes the same way, whether or not the email belongs to an account that
    /// may reset. Only an active, password-based account under the hourly limit gets a token.
    /// </summary>
    Task ForgotPasswordAsync(string email, CancellationToken ct = default);

    /// <summary>Throws InvalidPasswordResetTokenException for any bad token.</summary>
    Task ResetPasswordAsync(string rawToken, string newPassword, CancellationToken ct = default);
}
