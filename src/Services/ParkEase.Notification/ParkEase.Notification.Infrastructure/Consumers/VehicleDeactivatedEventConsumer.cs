using MassTransit;
using Microsoft.Extensions.Logging;
using ParkEase.Notification.Application.Interfaces;
using ParkEase.Notification.Application.Templates;
using ParkEase.Vehicle.Domain.Events;

namespace ParkEase.Notification.Infrastructure.Consumers;

/// <summary>Carries DriverId directly — no BookingDriverMap lookup needed.</summary>
public sealed class VehicleDeactivatedEventConsumer : IConsumer<VehicleDeactivatedEvent>
{
    private readonly INotificationService _notifications;

    public VehicleDeactivatedEventConsumer(INotificationService notifications)
        => _notifications = notifications;

    public async Task Consume(ConsumeContext<VehicleDeactivatedEvent> context)
    {
        var msg = context.Message;

        var data = new Dictionary<string, string> { ["PlateNumber"] = msg.PlateNumber };

        await _notifications.SendByUserIdAsync(
            msg.DriverId, EmailTemplates.VehicleDeactivated, msg.VehicleId, data, context.CancellationToken);
    }
}
