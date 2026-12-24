using MassTransit;
using Microsoft.Extensions.Logging;
using ParkEase.Booking.Domain.Events;
using ParkEase.Notification.Application.Interfaces;
using ParkEase.Notification.Application.Templates;
using ParkEase.Notification.Domain.Interfaces;

namespace ParkEase.Notification.Infrastructure.Consumers;

/// <summary>
/// Binds to Booking's BookingCreatedEvent exchange. Also the first place a
/// BookingId -> DriverId mapping is learned, so it's recorded in BookingDriverMap
/// for later lifecycle events (Confirmed/Cancelled/Completed/NoShow) that don't
/// carry DriverId themselves — see BookingDriverMap.cs for why.
/// </summary>
public sealed class BookingCreatedEventConsumer : IConsumer<BookingCreatedEvent>
{
    private readonly INotificationService _notifications;
    private readonly IBookingContextRepository _context;
    private readonly ILogger<BookingCreatedEventConsumer> _logger;

    public BookingCreatedEventConsumer(
        INotificationService notifications,
        IBookingContextRepository context,
        ILogger<BookingCreatedEventConsumer> logger)
    {
        _notifications = notifications;
        _context = context;
        _logger = logger;
    }

    public async Task Consume(ConsumeContext<BookingCreatedEvent> context)
    {
        var msg = context.Message;

        await _context.SaveContextAsync(
            msg.BookingId, msg.DriverId, msg.LotName, msg.SpotNumber, msg.TotalAmount, context.CancellationToken);

        var data = new Dictionary<string, string> { ["BookingId"] = msg.BookingId.ToString() }
            .WithContext(new BookingContext(msg.DriverId, msg.LotName, msg.SpotNumber, msg.TotalAmount));

        await _notifications.SendByUserIdAsync(
            msg.DriverId, EmailTemplates.BookingCreated, msg.BookingId, data, context.CancellationToken);

        _logger.LogInformation("[NOTIFICATION] Handled BookingCreatedEvent for booking {BookingId}", msg.BookingId);
    }
}
