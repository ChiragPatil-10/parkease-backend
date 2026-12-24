using MassTransit;
using Microsoft.Extensions.Logging;
using ParkEase.Booking.Domain.Events;
using ParkEase.Notification.Application.Interfaces;
using ParkEase.Notification.Application.Templates;
using ParkEase.Notification.Domain.Interfaces;

namespace ParkEase.Notification.Infrastructure.Consumers;

public sealed class BookingNoShowEventConsumer : IConsumer<BookingNoShowEvent>
{
    private readonly INotificationService _notifications;
    private readonly IBookingContextRepository _context;
    private readonly ILogger<BookingNoShowEventConsumer> _logger;

    public BookingNoShowEventConsumer(
        INotificationService notifications,
        IBookingContextRepository context,
        ILogger<BookingNoShowEventConsumer> logger)
    {
        _notifications = notifications;
        _context = context;
        _logger = logger;
    }

    public async Task Consume(ConsumeContext<BookingNoShowEvent> context)
    {
        var msg = context.Message;

        var booking = await _context.GetContextAsync(msg.BookingId, context.CancellationToken);
        if (booking is null)
        {
            _logger.LogWarning(
                "[NOTIFICATION] No DriverId on record for booking {BookingId} — skipping BookingNoShow email.",
                msg.BookingId);
            return;
        }

        var data = new Dictionary<string, string> { ["BookingId"] = msg.BookingId.ToString() }
            .WithContext(booking);

        await _notifications.SendByUserIdAsync(
            booking.DriverId, EmailTemplates.BookingNoShow, msg.BookingId, data, context.CancellationToken);
    }
}
