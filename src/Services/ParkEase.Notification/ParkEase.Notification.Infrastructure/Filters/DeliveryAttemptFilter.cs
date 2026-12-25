using MassTransit;
using ParkEase.Notification.Application.Services;

namespace ParkEase.Notification.Infrastructure.Filters;

/// <summary>Tells NotificationService whether another delivery follows, so only the last failure is written down as Failed.</summary>
public sealed class DeliveryAttemptFilter<T>(DeliveryAttempt attempt) : IFilter<ConsumeContext<T>> where T : class
{
    /// <summary>
    /// Waits between the deliveries of one message: a short mail-server or Auth outage is bridged. The whole
    /// time stays far below RabbitMQ's 30 minutes for one unconfirmed message.
    /// </summary>
    public static readonly TimeSpan[] Intervals =
        [TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(5)];

    public Task Send(ConsumeContext<T> context, IPipe<ConsumeContext<T>> next)
    {
        attempt.CanBeRetried = context.GetRetryAttempt() < Intervals.Length;
        return next.Send(context);
    }

    public void Probe(ProbeContext context) => context.CreateFilterScope("deliveryAttempt");
}
