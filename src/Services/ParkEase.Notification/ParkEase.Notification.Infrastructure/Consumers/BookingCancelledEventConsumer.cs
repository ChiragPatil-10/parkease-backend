using MassTransit;
using Microsoft.Extensions.Logging;
using ParkEase.Booking.Domain.Events;
using ParkEase.Notification.Application.Interfaces;
using ParkEase.Notification.Application.Templates;
using ParkEase.Notification.Domain.Interfaces;

namespace ParkEase.Notification.Infrastructure.Consumers;

public sealed class BookingCancelledEventConsumer : IConsumer<BookingCancelledEvent>
{
    private readonly INotificationService _notifications;
    private readonly IBookingContextRepository _context;
    private readonly ILogger<BookingCancelledEventConsumer> _logger;

    public BookingCancelledEventConsumer(
        INotificationService notifications,
        IBookingContextRepository context,
        ILogger<BookingCancelledEventConsumer> logger)
    {
        _notifications = notifications;
        _context = context;
        _logger = logger;
    }

    public async Task Consume(ConsumeContext<BookingCancelledEvent> context)
    {
        var msg = context.Message;

        var booking = await _context.GetContextAsync(msg.BookingId, context.CancellationToken);
        if (booking is null && msg.DriverId is { } driverId && driverId != Guid.Empty)
        {
            // Cancelled before BookingCreatedEvent was ever published: no map row exists,
            // so build the context from the event itself and remember it.
            booking = new BookingContext(driverId, msg.LotName, msg.SpotNumber, msg.TotalAmount);
            await _context.SaveContextAsync(
                msg.BookingId, driverId, msg.LotName, msg.SpotNumber, msg.TotalAmount, context.CancellationToken);
        }

        if (booking is null)
        {
            _logger.LogWarning(
                "[NOTIFICATION] No DriverId on record for booking {BookingId} — skipping BookingCancelled email.",
                msg.BookingId);
            return;
        }

        var data = new Dictionary<string, string>
        {
            ["BookingId"]     = msg.BookingId.ToString(),
            // Raw text kept available, but no template prints it and the summaries never echo it.
            ["CancelReason"]  = msg.CancelReason,
            [NotificationSummaries.CancelReasonTextKey] =
                NotificationSummaries.CancelReasonText(msg.CancelReasonCode, msg.CancelReason)
        }.WithContext(booking);

        if (!string.IsNullOrWhiteSpace(msg.CancelReasonCode))
            data[NotificationSummaries.CancelReasonCodeKey] = msg.CancelReasonCode;

        await _notifications.SendByUserIdAsync(
            booking.DriverId, EmailTemplates.BookingCancelled, msg.BookingId, data, context.CancellationToken);
    }
}
