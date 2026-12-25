using MassTransit;
using ParkEase.Auth.Infrastructure.Data;

namespace ParkEase.Auth.Infrastructure.Events;

/// <summary>
/// The MassTransit outbox, as in Payment and Booking: an event is stored in the Auth database with the change it
/// reports (IUnitOfWork) and sent to RabbitMQ afterwards. Auth consumes nothing, so it has no consumer part.
/// </summary>
public static class AuthOutbox
{
    public static void AddAuthOutbox(this IBusRegistrationConfigurator x)
        => x.AddEntityFrameworkOutbox<AuthDbContext>(o =>
        {
            o.UsePostgres();
            o.QueryDelay = TimeSpan.FromSeconds(2);
            o.UseBusOutbox();
        });
}
