using Microsoft.Extensions.Logging;
using ParkEase.Spot.Domain.Events;

namespace ParkEase.Spot.Infrastructure.Events;

/// <summary>
/// Placeholder publisher that logs events to console.
/// Replace with RabbitMQ / MassTransit / Azure Service Bus publisher when ready.
/// </summary>
public sealed class NoOpEventPublisher : IEventPublisher
{
    private readonly ILogger<NoOpEventPublisher> _logger;

    public NoOpEventPublisher(ILogger<NoOpEventPublisher> logger)
        => _logger = logger;

    public Task PublishAsync<T>(T domainEvent, CancellationToken ct = default)
        where T : IDomainEvent
    {
        _logger.LogInformation(
            "[EVENT] {EventType} occurred at {OccurredAt}: {@Payload}",
            typeof(T).Name,
            domainEvent.OccurredAt,
            domainEvent);

        return Task.CompletedTask;
    }
}
