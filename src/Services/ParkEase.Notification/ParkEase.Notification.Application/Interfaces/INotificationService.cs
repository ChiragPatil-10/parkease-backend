namespace ParkEase.Notification.Application.Interfaces;

public interface INotificationService
{
    /// <summary>
    /// Resolves the recipient's email via IAuthServiceClient by user id, renders the
    /// template for eventType, sends it, and logs the outcome. A temporary failure (Auth or the
    /// mail server is away) is thrown while the message can still be delivered again; the last
    /// failure, or one that no retry can fix, becomes a Failed NotificationLog row and is not thrown.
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
