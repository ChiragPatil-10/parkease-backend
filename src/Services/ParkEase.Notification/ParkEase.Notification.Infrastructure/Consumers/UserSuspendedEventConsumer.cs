using MassTransit;
using ParkEase.Auth.Domain.Events;
using ParkEase.Notification.Application.Interfaces;
using ParkEase.Notification.Application.Templates;

namespace ParkEase.Notification.Infrastructure.Consumers;

public sealed class UserSuspendedEventConsumer : IConsumer<UserSuspendedEvent>
{
    private readonly INotificationService _notifications;

    public UserSuspendedEventConsumer(INotificationService notifications)
        => _notifications = notifications;

    public async Task Consume(ConsumeContext<UserSuspendedEvent> context)
    {
        var msg = context.Message;
        var data = new Dictionary<string, string> { ["FullName"] = msg.FullName };

        await _notifications.SendDirectAsync(
            msg.Email, EmailTemplates.UserSuspended, msg.UserId, data, context.CancellationToken);
    }
}
