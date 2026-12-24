using MassTransit;
using ParkEase.Auth.Domain.Events;
using ParkEase.Notification.Application.Interfaces;
using ParkEase.Notification.Application.Templates;

namespace ParkEase.Notification.Infrastructure.Consumers;

public sealed class ManagerApplicationApprovedEventConsumer : IConsumer<ManagerApplicationApprovedEvent>
{
    private readonly INotificationService _notifications;

    public ManagerApplicationApprovedEventConsumer(INotificationService notifications)
        => _notifications = notifications;

    public async Task Consume(ConsumeContext<ManagerApplicationApprovedEvent> context)
    {
        var msg = context.Message;
        var data = new Dictionary<string, string> { ["BusinessName"] = msg.BusinessName };

        await _notifications.SendDirectAsync(
            msg.Email, EmailTemplates.ManagerApplicationApproved, msg.UserId, data, context.CancellationToken);
    }
}
