using MassTransit;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;

namespace ParkEase.ServiceDefaults;

/// <summary>
/// RabbitMQ delivers at least once. This filter remembers for 24 hours which messages a queue has handled and
/// skips a second delivery to that same queue.
///
/// The key contains the queue name. A published event has the same MessageId in every queue it reaches, so a key
/// made of the MessageId alone lets one service mark the event as handled for all others: Payment then skipped
/// cancellations that only Notification had handled. Queue names are unique across the services, which share one
/// Redis.
///
/// Redis is a second line of defence, the consumers check their own state as well. So a Redis failure never stops
/// a message, and it never makes a message that was handled look like a failed one.
/// </summary>
public sealed class IdempotencyFilter<T> : IFilter<ConsumeContext<T>> where T : class
{
    private static readonly DistributedCacheEntryOptions Lifetime = new()
    {
        AbsoluteExpirationRelativeToNow = TimeSpan.FromHours(24)
    };

    private readonly IDistributedCache             _cache;
    private readonly ILogger<IdempotencyFilter<T>> _logger;

    public IdempotencyFilter(IDistributedCache cache, ILogger<IdempotencyFilter<T>> logger)
    {
        _cache  = cache;
        _logger = logger;
    }

    public static string Key(Uri queueAddress, Guid messageId)
        => $"idempotency:message:{queueAddress.AbsolutePath.Trim('/')}:{messageId}";

    public async Task Send(ConsumeContext<T> context, IPipe<ConsumeContext<T>> next)
    {
        if (context.MessageId is not { } messageId)
        {
            await next.Send(context); // nothing to recognise a second delivery by
            return;
        }

        var key = Key(context.ReceiveContext.InputAddress, messageId);

        if (await WasHandledAsync(key, context.CancellationToken))
        {
            _logger.LogInformation(
                "[IDEMPOTENCY] Skipping redelivered message {MessageId} of type {MessageType}: this queue already handled it.",
                messageId, typeof(T).Name);
            return;
        }

        await next.Send(context);
        await RememberAsync(key);
    }

    public void Probe(ProbeContext context) => context.CreateFilterScope("idempotency");

    private async Task<bool> WasHandledAsync(string key, CancellationToken ct)
    {
        try
        {
            return await _cache.GetStringAsync(key, ct) is not null;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            _logger.LogWarning(ex, "[IDEMPOTENCY] Redis could not be read; the message is handled without this check.");
            return false;
        }
    }

    private async Task RememberAsync(string key)
    {
        try
        {
            await _cache.SetStringAsync(key, "1", Lifetime, CancellationToken.None);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "[IDEMPOTENCY] The message was handled but could not be remembered in Redis.");
        }
    }
}
