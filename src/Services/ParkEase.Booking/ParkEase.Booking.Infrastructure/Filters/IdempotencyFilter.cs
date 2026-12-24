using MassTransit;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;

namespace ParkEase.Booking.Infrastructure.Filters;

/// <summary>
/// RabbitMQ delivers at-least-once. Without this filter, a redelivered message
/// (e.g. SpotReservedEvent after a transient consumer crash or network blip) would
/// double-transition the saga state machine — reserving the same spot twice, or
/// double-publishing BookingCreatedEvent. Key namespace is "idempotency:{MessageId}",
/// distinct from the HTTP-layer "idempotency:http:{IdempotencyKey}" namespace used by
/// BookingService for double-submit prevention on POST /api/bookings — the two guard
/// different things and must never collide.
/// </summary>
public sealed class IdempotencyFilter<T> : IFilter<ConsumeContext<T>> where T : class
{
    private const string KeyPrefix = "idempotency:";
    private static readonly TimeSpan Ttl = TimeSpan.FromHours(24);

    private readonly IDistributedCache             _cache;
    private readonly ILogger<IdempotencyFilter<T>> _logger;

    public IdempotencyFilter(IDistributedCache cache, ILogger<IdempotencyFilter<T>> logger)
    {
        _cache  = cache;
        _logger = logger;
    }

    public async Task Send(ConsumeContext<T> context, IPipe<ConsumeContext<T>> next)
    {
        var messageId = context.MessageId ?? Guid.NewGuid();
        var key       = $"{KeyPrefix}{messageId}";

        var existing = await _cache.GetStringAsync(key, context.CancellationToken);
        if (existing is not null)
        {
            _logger.LogInformation(
                "[IDEMPOTENCY] Skipping redelivered message {MessageId} of type {MessageType} — already processed.",
                messageId, typeof(T).Name);
            return; // complete without calling next — do NOT reprocess
        }

        await next.Send(context);

        await _cache.SetStringAsync(
            key, "1",
            new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = Ttl },
            context.CancellationToken);
    }

    public void Probe(ProbeContext context) => context.CreateFilterScope("idempotency");
}
