using ParkEase.Booking.Application.Sagas;

namespace ParkEase.Booking.Application.Interfaces;

/// <summary>
/// Abstracts sending commands into the BookingFulfillmentStateMachine saga, so the
/// Application layer doesn't need a direct MassTransit dependency (MassTransit/
/// MassTransit.RabbitMQ/MassTransit.EntityFrameworkCore are Infrastructure-only
/// packages, same convention as IEventPublisher → RabbitMqEventPublisher).
/// Implemented in Infrastructure/Sagas using ISendEndpointProvider against the
/// saga's own input queue.
/// </summary>
public interface ISagaTrigger
{
    /// <summary>Call it BEFORE IBookingRepository.AddAsync, which stores the booking and this command together.</summary>
    Task SendAsync(CreateBookingCommand command, CancellationToken ct = default);
    Task SendAsync(CheckOutBookingCommand command, CancellationToken ct = default);
    Task SendAsync(CancelBookingCommand command, CancellationToken ct = default);
    Task SendAsync(MarkNoShowCommand command, CancellationToken ct = default);
}
