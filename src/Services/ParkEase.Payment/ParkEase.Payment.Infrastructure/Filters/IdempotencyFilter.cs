using MassTransit;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;

namespace ParkEase.Payment.Infrastructure.Filters;

/// <summary>
/// RabbitMQ delivers at-least-once. Without this filter, a redelivered message
/// (e.g. BookingCreatedEvent after a transient consumer crash or network blip)
/// would double-create a Razorpay order and a duplicate PaymentEntity for the same
/// booking. Copied verbatim from Booking's IdempotencyFilter&lt;T&gt; — there's no
/// shared kernel to put it in instead (BuildingBlocks/ is empty, per convention).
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
