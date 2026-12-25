using MassTransit;
using ParkEase.Payment.Infrastructure.Persistence;

namespace ParkEase.Payment.Infrastructure.Events;

/// <summary>
/// The MassTransit outbox. A published message is first stored in the payment database and is saved together
/// with the payment, in one transaction; a background service then sends it to RabbitMQ and keeps trying until
/// that works. So a driver who paid can never be left with an unconfirmed booking because RabbitMQ or this
/// service stopped at the wrong moment.
///
/// For the code that publishes this means: publish first, then save. A message published after the last save
/// of a request is not stored and never sent. Consumers save their messages when they finish.
/// </summary>
public static class PaymentOutbox
{
    public static void AddPaymentOutbox(this IBusRegistrationConfigurator x)
    {
        x.AddEntityFrameworkOutbox<PaymentDbContext>(o =>
        {
            o.UsePostgres();
            o.QueryDelay = TimeSpan.FromSeconds(1); // the driver is waiting for the confirmation
            // A second delivery of a message is recognised for a day. This inbox is the only such check Payment has;
            // it is stored in the same transaction as the payment, which a marker in Redis could never be.
            o.DuplicateDetectionWindow = TimeSpan.FromHours(24);
            o.UseBusOutbox();
        });

        // Consumers: the payment change, the messages and "this message was handled" are one transaction.
        x.AddConfigureEndpointsCallback((context, _, cfg) => cfg.UseEntityFrameworkOutbox<PaymentDbContext>(context));
    }
}
