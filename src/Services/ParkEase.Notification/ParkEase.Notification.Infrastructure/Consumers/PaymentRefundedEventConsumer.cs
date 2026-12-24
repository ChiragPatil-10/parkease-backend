using MassTransit;
using Microsoft.Extensions.Logging;
using ParkEase.Notification.Application.Interfaces;
using ParkEase.Notification.Application.Templates;
using ParkEase.Notification.Domain.Interfaces;
using ParkEase.Payment.Domain.Events;

namespace ParkEase.Notification.Infrastructure.Consumers;

public sealed class PaymentRefundedEventConsumer : IConsumer<PaymentRefundedEvent>
{
    private readonly INotificationService _notifications;
    private readonly IBookingContextRepository _context;
    private readonly ILogger<PaymentRefundedEventConsumer> _logger;

    public PaymentRefundedEventConsumer(
        INotificationService notifications,
        IBookingContextRepository context,
        ILogger<PaymentRefundedEventConsumer> logger)
    {
        _notifications = notifications;
        _context = context;
        _logger = logger;
    }

    public async Task Consume(ConsumeContext<PaymentRefundedEvent> context)
    {
        var msg = context.Message;

        var booking = await _context.GetContextAsync(msg.BookingId, context.CancellationToken);
        if (booking is null)
        {
            _logger.LogWarning(
                "[NOTIFICATION] No DriverId on record for booking {BookingId} — skipping PaymentRefunded email.",
                msg.BookingId);
            return;
        }

        var data = new Dictionary<string, string>
        {
            ["BookingId"] = msg.BookingId.ToString(),
            ["Amount"]    = msg.Amount.ToString("N2")
        }.WithContext(booking, msg.Amount);

        await _notifications.SendByUserIdAsync(
            booking.DriverId, EmailTemplates.PaymentRefunded, msg.PaymentId, data, context.CancellationToken);
    }
}
