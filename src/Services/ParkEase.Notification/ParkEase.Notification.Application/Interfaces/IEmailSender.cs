namespace ParkEase.Notification.Application.Interfaces;

/// <summary>Email-only dispatch — no SMS, per spec §4.</summary>
public interface IEmailSender
{
    /// <summary>
    /// Sends a single HTML email. Implementations must throw on failure (rather than
    /// swallow it) — the caller (NotificationService) is responsible for catching,
    /// logging a Failed NotificationLog row, and NOT rethrowing into the consumer.
    /// </summary>
    Task SendAsync(string toEmail, string subject, string htmlBody, CancellationToken ct = default);
}
