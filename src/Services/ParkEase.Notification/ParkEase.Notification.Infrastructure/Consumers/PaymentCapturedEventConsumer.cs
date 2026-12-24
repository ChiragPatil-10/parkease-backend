using MassTransit;
using Microsoft.Extensions.Logging;
using ParkEase.Notification.Application.Interfaces;
using ParkEase.Notification.Application.Templates;
using ParkEase.Notification.Domain.Interfaces;
using ParkEase.Payment.Domain.Events;

namespace ParkEase.Notification.Infrastructure.Consumers;

/// <summary>
/// Binds to Payment's PaymentCapturedEvent exchange — currently audit-only with no
/// consumer anywhere else, so this is its first consumer (per spec §2). Uses the
/// same BookingDriverMap lookup as the Booking lifecycle consumers, since
/// PaymentCapturedEvent carries BookingId but not DriverId.
/// </summary>
public sealed class PaymentCapturedEventConsumer : IConsumer<PaymentCapturedEvent>
{
    private readonly INotificationService _notifications;
    private readonly IBookingContextRepository _context;
    private readonly ILogger<PaymentCapturedEventConsumer> _logger;

    public PaymentCapturedEventConsumer(
        INotificationService notifications,
        IBookingContextRepository context,
        ILogger<PaymentCapturedEventConsumer> logger)
    {
        _notifications = notifications;
        _context = context;
        _logger = logger;
    }

    public async Task Consume(ConsumeContext<PaymentCapturedEvent> context)
    {
        var msg = context.Message;

        var booking = await _context.GetContextAsync(msg.BookingId, context.CancellationToken);
        if (booking is null)
        {
            _logger.LogWarning(
                "[NOTIFICATION] No DriverId on record for booking {BookingId} — skipping PaymentCaptured email.",
                msg.BookingId);
            return;
        }

        var data = new Dictionary<string, string>
        {
            ["BookingId"]       = msg.BookingId.ToString(),
            ["Amount"]          = msg.Amount.ToString("N2"),
            ["GatewayOrderId"]  = msg.GatewayOrderId
        }.WithContext(booking, msg.Amount);

        await _notifications.SendByUserIdAsync(
            booking.DriverId, EmailTemplates.PaymentCaptured, msg.PaymentId, data, context.CancellationToken);
    }
}
