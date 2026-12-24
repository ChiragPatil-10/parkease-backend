using MassTransit;
using ParkEase.Auth.Domain.Events;
using ParkEase.Notification.Application.Interfaces;
using ParkEase.Notification.Application.Templates;

namespace ParkEase.Notification.Infrastructure.Consumers;

public sealed class ManagerApplicationRejectedEventConsumer : IConsumer<ManagerApplicationRejectedEvent>
{
    private readonly INotificationService _notifications;

    public ManagerApplicationRejectedEventConsumer(INotificationService notifications)
        => _notifications = notifications;

    public async Task Consume(ConsumeContext<ManagerApplicationRejectedEvent> context)
    {
        var msg = context.Message;
        var data = new Dictionary<string, string>
        {
            ["BusinessName"] = msg.BusinessName,
            ["Feedback"]     = string.IsNullOrWhiteSpace(msg.Feedback)
                ? LotRejectedEventConsumer.NoFeedbackText
                : msg.Feedback.Trim(),
        };

        await _notifications.SendDirectAsync(
            msg.Email, EmailTemplates.ManagerApplicationRejected, msg.UserId, data, context.CancellationToken);
    }
}
