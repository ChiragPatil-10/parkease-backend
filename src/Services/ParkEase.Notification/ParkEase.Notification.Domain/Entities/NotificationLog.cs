using ParkEase.Notification.Domain.Enums;

namespace ParkEase.Notification.Domain.Entities;

/// <summary>
/// Audit record of every notification attempt (successful or not). One row per
/// dispatch attempt — mirrors the "never let a failed send crash the operation"
/// philosophy used across the other services: a failed SMTP send still produces a
/// row here (Status = Failed, ErrorMessage populated) rather than throwing.
/// </summary>
public sealed class NotificationLog
{
    public Guid                Id              { get; private set; }
    public string              RecipientEmail  { get; private set; } = string.Empty;
    public string              EventType       { get; private set; } = string.Empty;
    public string              Subject         { get; private set; } = string.Empty;
    public NotificationStatus  Status          { get; private set; }
    public string?             ErrorMessage    { get; private set; }
    public DateTime            SentAt          { get; private set; }
    public Guid                RelatedEntityId { get; private set; }

    // Driver-safe, display-ready text. Null on rows written before these columns existed.
    public string?             Title           { get; private set; }
    public string?             Message         { get; private set; }
    public Guid?               BookingId       { get; private set; }

    private NotificationLog() { }

    public static NotificationLog CreateSent(
        string recipientEmail,
        string eventType,
        string subject,
        Guid   relatedEntityId,
        string? title     = null,
        string? message   = null,
        Guid?   bookingId = null)
    {
        return new NotificationLog
        {
            Id              = Guid.NewGuid(),
            RecipientEmail  = recipientEmail.Trim().ToLowerInvariant(),
            EventType       = eventType,
            Subject         = subject,
            Status          = NotificationStatus.Sent,
            RelatedEntityId = relatedEntityId,
            Title           = title,
            Message         = message,
            BookingId       = bookingId,
            SentAt          = DateTime.UtcNow
        };
    }

    public static NotificationLog CreateFailed(
        string recipientEmail,
        string eventType,
        string subject,
        Guid   relatedEntityId,
        string errorMessage,
        string? title     = null,
        string? message   = null,
        Guid?   bookingId = null)
    {
        return new NotificationLog
        {
            Id              = Guid.NewGuid(),
            RecipientEmail  = recipientEmail.Trim().ToLowerInvariant(),
            EventType       = eventType,
            Subject         = subject,
            Status          = NotificationStatus.Failed,
            ErrorMessage    = string.IsNullOrWhiteSpace(errorMessage) ? "Unknown error." : errorMessage.Trim(),
            RelatedEntityId = relatedEntityId,
            Title           = title,
            Message         = message,
            BookingId       = bookingId,
            SentAt          = DateTime.UtcNow
        };
    }
}
