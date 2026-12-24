using MassTransit;
using Microsoft.Extensions.Logging;
using ParkEase.Booking.Domain.Events;
using ParkEase.Notification.Application.Interfaces;
using ParkEase.Notification.Application.Templates;
using ParkEase.Notification.Domain.Interfaces;

namespace ParkEase.Notification.Infrastructure.Consumers;

public sealed class BookingConfirmedEventConsumer : IConsumer<BookingConfirmedEvent>
{
    private readonly INotificationService _notifications;
    private readonly IBookingContextRepository _context;
    private readonly ILogger<BookingConfirmedEventConsumer> _logger;

    public BookingConfirmedEventConsumer(
        INotificationService notifications,
        IBookingContextRepository context,
        ILogger<BookingConfirmedEventConsumer> logger)
    {
        _notifications = notifications;
        _context = context;
        _logger = logger;
    }

    public async Task Consume(ConsumeContext<BookingConfirmedEvent> context)
    {
        var msg = context.Message;

        var booking = await _context.GetContextAsync(msg.BookingId, context.CancellationToken);
        if (booking is null)
        {
            _logger.LogWarning(
                "[NOTIFICATION] No DriverId on record for booking {BookingId} — skipping BookingConfirmed email.",
                msg.BookingId);
            return;
        }

        var data = new Dictionary<string, string> { ["BookingId"] = msg.BookingId.ToString() }
            .WithContext(booking);

        await _notifications.SendByUserIdAsync(
            booking.DriverId, EmailTemplates.BookingConfirmed, msg.BookingId, data, context.CancellationToken);
    }
}
