using MassTransit;
using Microsoft.Extensions.Logging;
using ParkEase.Auth.Application.Interface;
using ParkEase.Auth.Domain.Interface;
using ParkEase.Auth.Infrastructure.Data;

namespace ParkEase.Auth.Infrastructure.Events;

/// <summary>
/// Stores Auth's domain events in the outbox (see AuthOutbox); RabbitMQ may be away. Each event type gets its own
/// exchange, which ParkEase.Notification's consumers are bound to by namespace and type name.
/// Only the type is logged: every payload holds a name and an email, and one holds a reset token.
/// </summary>
public sealed class RabbitMqEventPublisher(
    IPublishEndpoint publishEndpoint, AuthDbContext db, ILogger<RabbitMqEventPublisher> logger) : IEventPublisher
{
    public async Task PublishAsync<T>(T domainEvent, CancellationToken ct = default) where T : IDomainEvent
    {
        await publishEndpoint.Publish(domainEvent, ct);
        await db.SaveChangesAsync(ct); // the outbox holds the event only until something is saved

        logger.LogInformation("[RABBITMQ] Stored {EventType} for sending", typeof(T).Name);
    }
}
