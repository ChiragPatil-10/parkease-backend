namespace ParkEase.Auth.Application.Services;

/// <summary>
/// Thrown for an unknown, expired or used reset token. One message for every cause, so the
/// response never says which. Mapped to HTTP 400 by the API's exception middleware.
/// </summary>
public sealed class InvalidPasswordResetTokenException : Exception
{
    public const string DefaultMessage = "This reset link is invalid or has expired.";

    public InvalidPasswordResetTokenException() : base(DefaultMessage) { }
}
