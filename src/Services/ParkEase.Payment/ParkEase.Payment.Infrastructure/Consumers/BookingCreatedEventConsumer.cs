using MassTransit;
using Microsoft.Extensions.Logging;
using ParkEase.Booking.Application.Sagas;
using ParkEase.Booking.Domain.Events;
using ParkEase.Payment.Application.Interfaces;
using ParkEase.Payment.Domain.Entities;

namespace ParkEase.Payment.Infrastructure.Consumers;

/// <summary>
/// Binds to Booking's BookingCreatedEvent exchange (namespace-matched, per §0).
/// Calls the Razorpay Orders API and saves the payment as Created (awaiting payment).
/// If the order cannot be created it saves a Failed payment and publishes
/// PaymentFailedEvent so the saga cancels the booking.
/// </summary>
public sealed class BookingCreatedEventConsumer : IConsumer<BookingCreatedEvent>
{
    internal const string DriverSafeFailureReason = "Payment could not be set up.";

    private readonly IPaymentGatewayClient                      _gateway;
    private readonly IPaymentRepository                         _repo;
    private readonly IEventPublisher                            _publisher;
    private readonly ILogger<BookingCreatedEventConsumer>       _logger;

    public BookingCreatedEventConsumer(
        IPaymentGatewayClient gateway,
        IPaymentRepository repo,
        IEventPublisher publisher,
        ILogger<BookingCreatedEventConsumer> logger)
    {
        _gateway   = gateway;
        _repo      = repo;
        _publisher = publisher;
        _logger    = logger;
    }

    public async Task Consume(ConsumeContext<BookingCreatedEvent> context)
    {
        var msg = context.Message;

        // Defensive idempotency at the domain level, on top of the inbox's
        // message-id-level guard — protects against a redelivery that slips through
        // with a different MessageId but the same BookingId.
        var existing = await _repo.GetByBookingIdAsync(msg.BookingId, context.CancellationToken);
        if (existing is not null)
        {
            _logger.LogInformation(
                "[PAYMENT] Payment already exists for booking {BookingId} — skipping.", msg.BookingId);
            return;
        }

        try
        {
            var orderId = await _gateway.CreateOrderAsync(msg.BookingId, msg.TotalAmount, context.CancellationToken);

            var payment = PaymentEntity.Create(msg.BookingId, msg.DriverId, msg.TotalAmount, orderId);
            await _repo.AddAsync(payment, context.CancellationToken);

            // Nothing is published: the booking stays Pending until the driver pays
            // (verify endpoint or webhook publishes PaymentPaidEvent) or the timeout cancels it.
            _logger.LogInformation(
                "[PAYMENT] Order {OrderId} created for booking {BookingId} — payment {PaymentId} awaiting payment",
                orderId, msg.BookingId, payment.PaymentId);
        }
        // Razorpay may be back in a moment: let the message be delivered again (PaymentRetry) before the booking is given up.
        catch (PaymentGatewayException ex) when (ex.IsTemporary && context.GetRetryAttempt() < PaymentRetry.Intervals.Length)
        {
            _logger.LogWarning(ex, "[PAYMENT] No order for booking {BookingId} yet, trying again.", msg.BookingId);
            throw;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            PaymentMetrics.OrdersFailed.Add(1);
            var reason = ex.Message;

            // Persisted as Failed (rather than not persisted at all) so the GET
            // endpoints have something to show the driver — see §3.
            var payment = PaymentEntity.CreateFailed(msg.BookingId, msg.DriverId, msg.TotalAmount, reason);
            await _repo.AddAsync(payment, context.CancellationToken);

            // The saga copies this text into the cancel reason, which Notification emails to the driver,
            // so the event carries a fixed generic message. The raw reason stays on the payment and in the log.
            await _publisher.PublishAsync(
                new PaymentFailedEvent(msg.BookingId, DriverSafeFailureReason), context.CancellationToken);

            _logger.LogWarning(ex,
                "[PAYMENT] Failed to hold payment for booking {BookingId}: {Reason}",
                msg.BookingId, reason);
        }
    }
}
