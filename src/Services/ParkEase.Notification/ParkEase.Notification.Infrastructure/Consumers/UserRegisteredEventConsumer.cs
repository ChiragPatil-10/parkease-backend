using MassTransit;
using ParkEase.Auth.Domain.Events;
using ParkEase.Notification.Application.Interfaces;
using ParkEase.Notification.Application.Templates;

namespace ParkEase.Notification.Infrastructure.Consumers;

public sealed class UserRegisteredEventConsumer : IConsumer<UserRegisteredEvent>
{
    private readonly INotificationService _notifications;

    public UserRegisteredEventConsumer(INotificationService notifications)
        => _notifications = notifications;

    public async Task Consume(ConsumeContext<UserRegisteredEvent> context)
    {
        var msg = context.Message;
        var data = new Dictionary<string, string> { ["FullName"] = msg.FullName };

        await _notifications.SendDirectAsync(
            msg.Email, EmailTemplates.UserRegistered, msg.UserId, data, context.CancellationToken);
    }
}
