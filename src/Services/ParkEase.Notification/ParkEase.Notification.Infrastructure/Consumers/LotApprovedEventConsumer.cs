using MassTransit;
using Microsoft.Extensions.Logging;
using ParkEase.Notification.Application.Interfaces;
using ParkEase.Notification.Application.Templates;
using ParkEase.ParkingLot.Domain.Events;

namespace ParkEase.Notification.Infrastructure.Consumers;

/// <summary>
/// Carries ManagerId directly — no lookup table needed. (LotRejectedEvent has its own
/// consumer, LotRejectedEventConsumer.)
/// </summary>
public sealed class LotApprovedEventConsumer : IConsumer<LotApprovedEvent>
{
    private readonly INotificationService _notifications;

    public LotApprovedEventConsumer(INotificationService notifications)
        => _notifications = notifications;

    public async Task Consume(ConsumeContext<LotApprovedEvent> context)
    {
        var msg = context.Message;

        var data = new Dictionary<string, string> { ["LotName"] = msg.LotName };

        await _notifications.SendByUserIdAsync(
            msg.ManagerId, EmailTemplates.LotApproved, msg.LotId, data, context.CancellationToken);
    }
}
