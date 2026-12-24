using MassTransit;
using Microsoft.Extensions.Logging;
using ParkEase.Booking.Domain.Events;
using ParkEase.Notification.Application.Interfaces;
using ParkEase.Notification.Application.Templates;
using ParkEase.Notification.Domain.Interfaces;

namespace ParkEase.Notification.Infrastructure.Consumers;

public sealed class BookingCompletedEventConsumer : IConsumer<BookingCompletedEvent>
{
    private readonly INotificationService _notifications;
    private readonly IBookingContextRepository _context;
    private readonly ILogger<BookingCompletedEventConsumer> _logger;

    public BookingCompletedEventConsumer(
        INotificationService notifications,
        IBookingContextRepository context,
        ILogger<BookingCompletedEventConsumer> logger)
    {
        _notifications = notifications;
        _context = context;
        _logger = logger;
    }

    public async Task Consume(ConsumeContext<BookingCompletedEvent> context)
    {
        var msg = context.Message;

        var booking = await _context.GetContextAsync(msg.BookingId, context.CancellationToken);
        if (booking is null)
        {
            _logger.LogWarning(
                "[NOTIFICATION] No DriverId on record for booking {BookingId} — skipping BookingCompleted email.",
                msg.BookingId);
            return;
        }

        var data = new Dictionary<string, string>
        {
            ["BookingId"]    = msg.BookingId.ToString(),
            ["FinalAmount"]  = msg.FinalAmount.ToString("N2")
        }.WithContext(booking, msg.FinalAmount);

        await _notifications.SendByUserIdAsync(
            booking.DriverId, EmailTemplates.BookingCompleted, msg.BookingId, data, context.CancellationToken);
    }
}
