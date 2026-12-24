using MassTransit;
using ParkEase.Booking.Application.Interfaces;
using ParkEase.Booking.Application.Sagas;

namespace ParkEase.Booking.Infrastructure.Sagas;

/// <summary>
/// Sends commands into the BookingFulfillmentStateMachine saga via MassTransit's
/// publish endpoint — the saga's events are correlated by CorrelateById(BookingId),
/// and ConfigureEndpoints binds the saga's consumer queue to each command's exchange
/// automatically, so a plain Publish reaches the saga without needing a specific
/// send-endpoint address.
/// </summary>
public sealed class MassTransitSagaTrigger : ISagaTrigger
{
    private readonly IPublishEndpoint _publishEndpoint;

    public MassTransitSagaTrigger(IPublishEndpoint publishEndpoint)
    {
        _publishEndpoint = publishEndpoint;
    }

    public Task SendAsync(CreateBookingCommand command, CancellationToken ct = default)
        => _publishEndpoint.Publish(command, ct);

    public Task SendAsync(CheckOutBookingCommand command, CancellationToken ct = default)
        => _publishEndpoint.Publish(command, ct);

    public Task SendAsync(CancelBookingCommand command, CancellationToken ct = default)
        => _publishEndpoint.Publish(command, ct);

    public Task SendAsync(MarkNoShowCommand command, CancellationToken ct = default)
        => _publishEndpoint.Publish(command, ct);
}
