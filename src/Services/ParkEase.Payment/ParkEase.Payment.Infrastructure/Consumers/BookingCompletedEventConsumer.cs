using MassTransit;
using Microsoft.Extensions.Logging;
using ParkEase.Booking.Domain.Events;
using ParkEase.Payment.Application.Interfaces;
using ParkEase.Payment.Domain.Events;

namespace ParkEase.Payment.Infrastructure.Consumers;

/// <summary>
/// Binds to Booking's BookingCompletedEvent exchange. New payments are already Captured when
/// the driver pays, so this only acts on LEGACY rows still in Held (created before prepay):
/// it captures them in full and publishes PaymentCapturedEvent for audit. For a payment that is
/// already Captured it does nothing. It does NOT feed back into BookingFulfillmentStateMachine.
/// </summary>
public sealed class BookingCompletedEventConsumer : IConsumer<BookingCompletedEvent>
{
    private readonly IPaymentRepository                       _repo;
    private readonly IEventPublisher                          _publisher;
    private readonly ILogger<BookingCompletedEventConsumer>   _logger;

    public BookingCompletedEventConsumer(
        IPaymentRepository repo,
        IEventPublisher publisher,
        ILogger<BookingCompletedEventConsumer> logger)
    {
        _repo      = repo;
        _publisher = publisher;
        _logger    = logger;
    }

    public async Task Consume(ConsumeContext<BookingCompletedEvent> context)
    {
        var msg = context.Message;

        var payment = await _repo.GetByBookingIdAsync(msg.BookingId, context.CancellationToken);
        if (payment is null)
        {
            // No payment was ever held (e.g. it failed at creation time) — nothing to capture.
            _logger.LogWarning(
                "[PAYMENT] No payment found for completed booking {BookingId} — nothing to capture.",
                msg.BookingId);
            return;
        }

        if (payment.Status != Domain.Enums.PaymentStatus.Held)
        {
            // Already captured/voided/refunded/failed — likely a redelivery that
            // slipped past IdempotencyFilter<T> with a different MessageId.
            _logger.LogInformation(
                "[PAYMENT] Payment {PaymentId} for booking {BookingId} is already '{Status}' — skipping capture.",
                payment.PaymentId, msg.BookingId, payment.Status);
            return;
        }

        // SIMPLIFICATION: no partial capture in this design. If Booking's FinalAmount
        // differs from the amount we originally held, we log the discrepancy but still
        // capture the full held amount rather than reconciling against FinalAmount.
        if (msg.FinalAmount != payment.Amount)
        {
            _logger.LogWarning(
                "[PAYMENT] FinalAmount {FinalAmount} differs from held Amount {HeldAmount} for booking " +
                "{BookingId} — capturing the full held amount anyway (no partial capture support).",
                msg.FinalAmount, payment.Amount, msg.BookingId);
        }

        payment.MarkCaptured();
        await _repo.UpdateAsync(payment, context.CancellationToken);

        await _publisher.PublishAsync(
            new PaymentCapturedEvent(
                payment.PaymentId,
                payment.BookingId,
                payment.Amount,
                payment.GatewayOrderId,
                DateTime.UtcNow),
            context.CancellationToken);

        _logger.LogInformation(
            "[PAYMENT] Captured payment {PaymentId} for booking {BookingId}",
            payment.PaymentId, msg.BookingId);
    }
}
