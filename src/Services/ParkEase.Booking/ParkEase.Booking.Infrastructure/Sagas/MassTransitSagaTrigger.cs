using MassTransit;
using ParkEase.Booking.Application.Interfaces;
using ParkEase.Booking.Application.Sagas;
using ParkEase.Booking.Infrastructure.Data;

namespace ParkEase.Booking.Infrastructure.Sagas;

/// <summary>
/// Sends commands into the BookingFulfillmentStateMachine saga via MassTransit's
/// publish endpoint — the saga's events are correlated by CorrelateById(BookingId),
/// and ConfigureEndpoints binds the saga's consumer queue to each command's exchange
/// automatically, so a plain Publish reaches the saga without needing a specific
/// send-endpoint address.
/// </summary>
public sealed class MassTransitSagaTrigger(IPublishEndpoint publishEndpoint, BookingDbContext db) : ISagaTrigger
{
    // Saved together with the booking by IBookingRepository.AddAsync, so not here.
    public Task SendAsync(CreateBookingCommand command, CancellationToken ct = default)
        => publishEndpoint.Publish(command, ct);

    public Task SendAsync(CheckOutBookingCommand command, CancellationToken ct = default) => PublishAndSaveAsync(command, ct);

    public Task SendAsync(CancelBookingCommand command, CancellationToken ct = default) => PublishAndSaveAsync(command, ct);

    public Task SendAsync(MarkNoShowCommand command, CancellationToken ct = default) => PublishAndSaveAsync(command, ct);

    /// <summary>The outbox only holds the message until something is saved, and these commands change no booking themselves.</summary>
    private async Task PublishAndSaveAsync<T>(T command, CancellationToken ct) where T : class
    {
        await publishEndpoint.Publish(command, ct);
        await db.SaveChangesAsync(ct);
    }
}
