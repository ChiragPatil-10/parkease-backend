using MassTransit;
using ParkEase.Booking.Infrastructure.Data;

namespace ParkEase.Booking.Infrastructure.Events;

/// <summary>
/// The MassTransit outbox, as in Payment. A command or event is stored in the booking database in the same
/// transaction as the booking and sent to RabbitMQ afterwards, again and again until that works. So a saved
/// booking always reaches the saga, and a cancelled booking always reaches Payment for its refund.
/// Outside a consumer this means: publish first, then save.
/// </summary>
public static class BookingOutbox
{
    public static void AddBookingOutbox(this IBusRegistrationConfigurator x)
        => x.AddEntityFrameworkOutbox<BookingDbContext>(o =>
        {
            o.UsePostgres();
            o.QueryDelay = TimeSpan.FromSeconds(1); // the driver is waiting for the spot
            o.DuplicateDetectionWindow = TimeSpan.FromHours(24);
            o.UseBusOutbox();
        });
}
