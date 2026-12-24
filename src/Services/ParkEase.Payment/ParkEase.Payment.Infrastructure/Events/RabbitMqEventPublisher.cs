using MassTransit;
using Microsoft.Extensions.Logging;
using ParkEase.Payment.Application.Interfaces;

namespace ParkEase.Payment.Infrastructure.Events;

/// <summary>
/// Publishes events to RabbitMQ via MassTransit and the outbox: the message is sent once the payment change is
/// saved, so publish before saving (see <see cref="PaymentOutbox"/>). Each message type gets its own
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
        // A failure must reach the caller: nothing has been saved yet, so the whole step can be tried again.
        await _publishEndpoint.Publish(message, ct);

        _logger.LogInformation("[RABBITMQ] Stored {EventType} for sending: {@Payload}", typeof(T).Name, message);
    }
}
