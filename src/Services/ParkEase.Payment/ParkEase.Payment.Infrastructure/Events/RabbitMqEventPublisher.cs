using MassTransit;
using Microsoft.Extensions.Logging;
using ParkEase.Payment.Application.Interfaces;

namespace ParkEase.Payment.Infrastructure.Events;

/// <summary>
/// Publishes events to RabbitMQ via MassTransit. Each message type gets its own
/// fanout exchange automatically — this is how PaymentHeldEvent/PaymentFailedEvent
/// land on the same exchange the Booking saga is already listening on (namespace +
/// type name match, per §0), and how PaymentCapturedEvent/PaymentRefundedEvent
/// become available for any future audit consumer.
/// </summary>
public sealed class RabbitMqEventPublisher : IEventPublisher
{
    private readonly IPublishEndpoint                _publishEndpoint;
    private readonly ILogger<RabbitMqEventPublisher> _logger;

    public RabbitMqEventPublisher(
        IPublishEndpoint publishEndpoint,
        ILogger<RabbitMqEventPublisher> logger)
    {
        _publishEndpoint = publishEndpoint;
        _logger          = logger;
    }

    public async Task PublishAsync<T>(T message, CancellationToken ct = default) where T : class
    {
        try
        {
            await _publishEndpoint.Publish(message, ct);

            _logger.LogInformation(
                "[RABBITMQ] Published {EventType}: {@Payload}",
                typeof(T).Name,
                message);
        }
        catch (Exception ex)
        {
            // Never let a publish failure crash the consumer — the DB change is
            // already committed. Consider the MassTransit Outbox pattern for
            // guaranteed delivery (same caveat as Booking's publisher).
            _logger.LogError(ex,
                "[RABBITMQ] Failed to publish {EventType} — message lost.",
                typeof(T).Name);
        }
    }
}
