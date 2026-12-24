// ─────────────────────────────────────────────────────────────────────────────
// Mirrors ParkEase.Auth.Domain.Events — the six new events added upstream in Auth
// as part of this build (see ParkEase.Auth.Domain/Events/AuthDomainEvents.cs).
// Redeclared locally per convention (§0 in the other services): do NOT reference
// ParkEase.Auth's assemblies directly.
// ─────────────────────────────────────────────────────────────────────────────

using System.Text;

namespace ParkEase.Auth.Domain.Events
{
    public sealed record ManagerApplicationApprovedEvent(
        Guid     UserId,
        string   Email,
        string   FullName,
        string   BusinessName,
        DateTime OccurredAt);

    public sealed record ManagerApplicationRejectedEvent(
        Guid     UserId,
        string   Email,
        string   FullName,
        string   BusinessName,
        DateTime OccurredAt,
        string?  Feedback = null);

    public sealed record UserSuspendedEvent(
        Guid     UserId,
        string   Email,
        string   FullName,
        DateTime OccurredAt);

    public sealed record UserReactivatedEvent(
        Guid     UserId,
        string   Email,
        string   FullName,
        DateTime OccurredAt);

    public sealed record PasswordChangedEvent(
        Guid     UserId,
        string   Email,
        string   FullName,
        DateTime OccurredAt);

    /// <summary>
    /// Carries the RAW one-time reset token. Never log this event or its properties.
    /// </summary>
    public sealed record PasswordResetRequestedEvent(
        Guid     UserId,
        string   Email,
        string   FullName,
        string   ResetToken,
        DateTime ExpiresAtUtc,
        DateTime OccurredAt)
    {
        // Defense in depth for any code that calls ToString on the event.
        private bool PrintMembers(StringBuilder builder)
        {
            builder.Append("UserId = ").Append(UserId).Append(", ResetToken = [redacted]");
            return true;
        }
    }

    public sealed record UserRegisteredEvent(
        Guid     UserId,
        string   Email,
        string   FullName,
        string   Role,
        DateTime OccurredAt);
}
