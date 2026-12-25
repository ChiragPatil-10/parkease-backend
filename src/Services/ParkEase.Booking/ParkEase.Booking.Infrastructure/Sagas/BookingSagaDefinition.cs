using MassTransit;
using ParkEase.Booking.Infrastructure.Data;

namespace ParkEase.Booking.Infrastructure.Sagas;

/// <summary>
/// Endpoint settings for the booking saga queue.
///  - ConcurrentMessageLimit = 1: one saga message at a time, so a booking's messages are handled in
///    arrival order (a cancel can no longer run while the create activity is still reserving the spot).
///  - Message retry: an optimistic concurrency conflict (xmin) or a "create still in flight" cancel is
///    retried instead of faulting.
///  - Outbox (inside the retry): the saga row, the booking, the published messages and "this message was
///    handled" are one database transaction. A failed attempt leaves nothing behind, so the retry starts
///    clean, and a second delivery of a handled message is skipped.
/// </summary>
public class BookingSagaDefinition : SagaDefinition<BookingState>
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

        UseOutbox(endpointConfigurator, context);
    }

    /// <summary>Overridden only by tests that run without a database.</summary>
    protected virtual void UseOutbox(IReceiveEndpointConfigurator endpoint, IRegistrationContext context)
        => endpoint.UseEntityFrameworkOutbox<BookingDbContext>(context);
}
