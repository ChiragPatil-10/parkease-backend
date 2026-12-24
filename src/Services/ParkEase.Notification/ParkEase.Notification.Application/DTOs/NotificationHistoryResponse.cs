namespace ParkEase.Notification.Application.DTOs;

/// <summary>
/// Driver-safe notification row. Deliberately has no error text: raw provider/exception
/// messages stay in the database for operators and never reach clients.
/// </summary>
public sealed record NotificationHistoryResponse(
    Guid     Id,
    string   RecipientEmail,
    string   EventType,
    string   Title,
    string?  Message,
    string   Subject,
    string   Status,
    DateTime SentAt,
    Guid?    BookingId,
    Guid     RelatedEntityId);
