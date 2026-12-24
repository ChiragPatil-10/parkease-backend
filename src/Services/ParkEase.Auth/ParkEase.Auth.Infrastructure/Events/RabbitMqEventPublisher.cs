using MassTransit;
using Microsoft.Extensions.Logging;
using ParkEase.Auth.Application.Interface;
using ParkEase.Auth.Domain.Interface;

namespace ParkEase.Auth.Infrastructure.Events;

/// <summary>
/// Publishes Auth's domain events to RabbitMQ via MassTransit — the first time Auth
/// has needed to do this. Each message type gets its own fanout exchange
/// automatically, which is how ParkEase.Notification's consumers (bound to the
/// mirrored contracts in Notification.Infrastructure/Events/Contracts/AuthEvents.cs)
/// pick these up (namespace + type name match). Never lets a publish failure crash
/// the calling operation — same "never let publish failure crash the operation"
/// philosophy already used by every other service's RabbitMqEventPublisher.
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

    public async Task PublishAsync<T>(T domainEvent, CancellationToken ct = default) where T : IDomainEvent
    {
        try
        {
            await _publishEndpoint.Publish(domainEvent, ct);

            // A sensitive event (it carries a secret such as a reset token) is logged by type
            // only. Its payload is never handed to the logger, so no sink can ever see it.
            if (domainEvent is ISensitiveDomainEvent)
            {
                _logger.LogInformation(
                    "[RABBITMQ] Published {EventType} (payload not logged)", typeof(T).Name);
            }
            else
            {
                _logger.LogInformation(
                    "[RABBITMQ] Published {EventType}: {@Payload}",
                    typeof(T).Name,
                    domainEvent);
            }
        }
        catch (Exception ex)
        {
            // The DB change (approval/suspension/registration/etc.) is already
            // committed by this point — a lost notification email is acceptable;
            // a failed admin action is not. Consider a MassTransit Outbox for
            // guaranteed delivery later (same caveat noted in every other publisher).
            _logger.LogError(ex,
                "[RABBITMQ] Failed to publish {EventType} — message lost.",
                typeof(T).Name);
        }
    }
}
