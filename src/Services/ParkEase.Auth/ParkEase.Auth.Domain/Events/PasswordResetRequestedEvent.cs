using System.Text;
using ParkEase.Auth.Domain.Interface;

namespace ParkEase.Auth.Domain.Events;

/// <summary>
/// Published when an active user asks for a password reset. ResetToken is the RAW one-time
/// token, so the event is sensitive: it is never logged (see ISensitiveDomainEvent) and its
/// string form hides the token. Mirrored in ParkEase.Notification.Infrastructure/Events/
/// Contracts/AuthEvents.cs. Auth does not know the frontend URL; Notification builds the link.
/// </summary>
public sealed record PasswordResetRequestedEvent(
    Guid     UserId,
    string   Email,
    string   FullName,
    string   ResetToken,
    DateTime ExpiresAtUtc,
    DateTime OccurredAt) : ISensitiveDomainEvent
{
    // Defense in depth for any code that calls ToString on the event.
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("UserId = ").Append(UserId).Append(", ResetToken = [redacted]");
        return true;
    }
}
