using ParkEase.Notification.Application.DTOs;
using ParkEase.Notification.Application.Templates;
using ParkEase.Notification.Domain.Entities;

namespace ParkEase.Notification.Application.Mapping;

/// <summary>
/// NotificationLog -> API row. Never exposes ErrorMessage. Handles rows written before
/// Title/Message/BookingId existed.
/// </summary>
public static class NotificationHistoryMapper
{
    // For these events RelatedEntityId IS the booking id. For PaymentCaptured/PaymentRefunded
    // it is the PaymentId, so old payment rows get no booking link.
    private static readonly HashSet<string> BookingKeyedEvents = new(StringComparer.Ordinal)
    {
        EmailTemplates.BookingCreated,
        EmailTemplates.BookingConfirmed,
        EmailTemplates.BookingCancelled,
        EmailTemplates.BookingCompleted,
        EmailTemplates.BookingNoShow,
    };

    public static NotificationHistoryResponse ToResponse(NotificationLog n)
    {
        var title = string.IsNullOrWhiteSpace(n.Title)
            ? NotificationSummaries.Fallback(n.EventType).Title
            : n.Title;

        var bookingId = n.BookingId
            ?? (BookingKeyedEvents.Contains(n.EventType) && n.RelatedEntityId != Guid.Empty
                ? n.RelatedEntityId
                : (Guid?)null);

        return new NotificationHistoryResponse(
            n.Id,
            n.RecipientEmail,
            n.EventType,
            title,
            n.Message,
            n.Subject,
            n.Status.ToString(),
            n.SentAt,
            bookingId,
            n.RelatedEntityId);
    }
}
