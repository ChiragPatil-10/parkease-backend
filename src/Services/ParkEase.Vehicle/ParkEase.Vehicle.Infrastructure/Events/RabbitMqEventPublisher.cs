using MassTransit;
using Microsoft.Extensions.Logging;
using ParkEase.Vehicle.Application.Interfaces;
using ParkEase.Vehicle.Domain.Events;

namespace ParkEase.Vehicle.Infrastructure.Events;

/// <summary>
/// Publishes Vehicle domain events to RabbitMQ via MassTransit.
/// Each event type gets its own fanout exchange automatically — consumers
/// in Booking / Notification services bind their queues to those exchanges.
/// </summary>
public sealed class RabbitMqEventPublisher : IEventPublisher
{
    private readonly IPublishEndpoint                 _publishEndpoint;
    private readonly ILogger<RabbitMqEventPublisher>  _logger;

    public RabbitMqEventPublisher(
        IPublishEndpoint publishEndpoint,
        ILogger<RabbitMqEventPublisher> logger)
    {
        _publishEndpoint = publishEndpoint;
        _logger          = logger;
    }

    public async Task PublishAsync<T>(T domainEvent, CancellationToken ct = default)
        where T : IDomainEvent
    {
        try
        {
            await _publishEndpoint.Publish(domainEvent, ct);

            _logger.LogInformation(
                "[RABBITMQ] Published {EventType} at {OccurredAt}: {@Payload}",
                typeof(T).Name,
                domainEvent.OccurredAt,
                domainEvent);
        }
        catch (Exception ex)
        {
            // Never let a publish failure crash the vehicle operation.
            // The DB change is already committed — log and continue.
            // Consider adding the MassTransit Outbox pattern for guaranteed delivery.
            _logger.LogError(ex,
                "[RABBITMQ] Failed to publish {EventType} — message lost. " +
                "Consider outbox pattern for guaranteed delivery.",
                typeof(T).Name);
        }
    }
}
