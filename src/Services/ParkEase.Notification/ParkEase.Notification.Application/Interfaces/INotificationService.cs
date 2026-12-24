namespace ParkEase.Notification.Application.Interfaces;

public interface INotificationService
{
    /// <summary>
    /// Resolves the recipient's email via IAuthServiceClient by user id, renders the
    /// template for eventType, sends it, and logs the outcome. Never throws — all
    /// failures (lookup, render, send) are caught, logged as a Failed NotificationLog
    /// row, and swallowed so the calling MassTransit consumer completes successfully.
    /// </summary>
    Task SendByUserIdAsync(
        Guid recipientUserId,
        string eventType,
        Guid relatedEntityId,
        IReadOnlyDictionary<string, string> templateData,
        CancellationToken ct = default);

    /// <summary>
    /// Same as SendByUserIdAsync but for events that already carry the recipient's
    /// email directly (the new Auth-origin events — see §3 of the build spec), so no
    /// IAuthServiceClient round-trip is needed.
    /// </summary>
    Task SendDirectAsync(
        string recipientEmail,
        string eventType,
        Guid relatedEntityId,
        IReadOnlyDictionary<string, string> templateData,
        CancellationToken ct = default);
}
