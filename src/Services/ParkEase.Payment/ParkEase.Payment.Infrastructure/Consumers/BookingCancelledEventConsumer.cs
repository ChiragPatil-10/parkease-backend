using MassTransit;
using Microsoft.Extensions.Logging;
using ParkEase.Booking.Domain.Events;
using ParkEase.Payment.Application.Interfaces;
using ParkEase.Payment.Domain.Enums;

namespace ParkEase.Payment.Infrastructure.Consumers;

/// <summary>
/// Binds to Booking's BookingCancelledEvent exchange.
///   Created / Held  → Voided   (nothing was paid)
///   Captured        → refunded through Razorpay (a failed refund is logged and flagged RefundFailed,
///                     it never throws and is never retried in a loop)
/// Anything else is a redelivery and is skipped.
/// </summary>
public sealed class BookingCancelledEventConsumer : IConsumer<BookingCancelledEvent>
{
    private readonly IPaymentRepository                       _repo;
    private readonly IPaymentSettlementService                _settlement;
    private readonly ILogger<BookingCancelledEventConsumer>   _logger;

    public BookingCancelledEventConsumer(
        IPaymentRepository repo,
        IPaymentSettlementService settlement,
        ILogger<BookingCancelledEventConsumer> logger)
    {
        _repo       = repo;
        _settlement = settlement;
        _logger     = logger;
    }

    public async Task Consume(ConsumeContext<BookingCancelledEvent> context)
    {
        var msg = context.Message;

        var payment = await _repo.GetByBookingIdAsync(msg.BookingId, context.CancellationToken);
        if (payment is null)
        {
            _logger.LogWarning(
                "[PAYMENT] No payment found for cancelled booking {BookingId} — nothing to void/refund.",
                msg.BookingId);
            return;
        }

        switch (payment.Status)
        {
            case PaymentStatus.Created:
            case PaymentStatus.Held:
                payment.MarkVoided();
                await _repo.UpdateAsync(payment, context.CancellationToken);
                _logger.LogInformation(
                    "[PAYMENT] Voided payment {PaymentId} for cancelled booking {BookingId}",
                    payment.PaymentId, msg.BookingId);
                break;

            case PaymentStatus.Captured:
                await _settlement.RefundAsync(payment, context.CancellationToken);
                break;

            default:
                // Already Voided/Refunded/RefundFailed/Failed — likely a redelivery. No-op.
                _logger.LogInformation(
                    "[PAYMENT] Payment {PaymentId} for booking {BookingId} is already '{Status}' — skipping.",
                    payment.PaymentId, msg.BookingId, payment.Status);
                break;
        }
    }
}
