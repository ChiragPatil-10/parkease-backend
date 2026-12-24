using MassTransit;
using ParkEase.Notification.Application.Interfaces;
using ParkEase.Notification.Application.Templates;
using ParkEase.ParkingLot.Domain.Events;

namespace ParkEase.Notification.Infrastructure.Consumers;

/// <summary>
/// Emails the manager when an admin rejects their lot. Carries ManagerId directly, so
/// the recipient is resolved from Auth by id (same as LotApprovedEventConsumer).
/// The admin's feedback goes only into the email body; the in-app summary never echoes it.
/// </summary>
public sealed class LotRejectedEventConsumer : IConsumer<LotRejectedEvent>
{
    public const string NoFeedbackText = "No feedback was given.";

    private readonly INotificationService _notifications;

    public LotRejectedEventConsumer(INotificationService notifications)
        => _notifications = notifications;

    public async Task Consume(ConsumeContext<LotRejectedEvent> context)
    {
        var msg = context.Message;

        var data = new Dictionary<string, string>
        {
            ["LotName"]  = msg.LotName,
            ["Feedback"] = string.IsNullOrWhiteSpace(msg.Feedback) ? NoFeedbackText : msg.Feedback.Trim(),
        };

        await _notifications.SendByUserIdAsync(
            msg.ManagerId, EmailTemplates.LotRejected, msg.LotId, data, context.CancellationToken);
    }
}
