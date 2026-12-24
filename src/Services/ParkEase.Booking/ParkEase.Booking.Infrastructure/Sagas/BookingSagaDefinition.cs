using MassTransit;

namespace ParkEase.Booking.Infrastructure.Sagas;

/// <summary>
/// Endpoint settings for the booking saga queue.
///  - ConcurrentMessageLimit = 1: one saga message at a time, so a booking's messages are handled in
///    arrival order (a cancel can no longer run while the create activity is still reserving the spot).
///  - Message retry: an optimistic concurrency conflict (xmin) or a "create still in flight" cancel is
///    retried instead of faulting. The global IdempotencyFilter wraps this retry, so its key is only
///    stored after a consume that finally succeeded.
///  - In-memory outbox (inside the retry, so every attempt gets a fresh one): messages published in an
///    activity are delivered only after the saga row is saved, and are dropped if the attempt fails.
/// </summary>
public sealed class BookingSagaDefinition : SagaDefinition<BookingState>
{
    public BookingSagaDefinition()
    {
        ConcurrentMessageLimit = 1;
    }

    protected override void ConfigureSaga(
        IReceiveEndpointConfigurator endpointConfigurator,
        ISagaConfigurator<BookingState> sagaConfigurator,
        IRegistrationContext context)
    {
        endpointConfigurator.UseMessageRetry(r => r.Intervals(
            TimeSpan.FromMilliseconds(100),
            TimeSpan.FromMilliseconds(500),
            TimeSpan.FromSeconds(1),
            TimeSpan.FromSeconds(2),
            TimeSpan.FromSeconds(5)));

        endpointConfigurator.UseInMemoryOutbox(context);
    }
}
