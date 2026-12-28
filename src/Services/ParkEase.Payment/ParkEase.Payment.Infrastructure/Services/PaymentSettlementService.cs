using Microsoft.Extensions.Logging;
using ParkEase.Booking.Application.Sagas;
using ParkEase.Payment.Application.Interfaces;
using ParkEase.Payment.Domain.Entities;
using ParkEase.Payment.Domain.Enums;
using ParkEase.Payment.Domain.Events;

namespace ParkEase.Payment.Infrastructure.Services;

public sealed class PaymentSettlementService : IPaymentSettlementService
{
    private readonly IPaymentRepository     _repo;
    private readonly IPaymentGatewayClient  _gateway;
    private readonly IEventPublisher        _publisher;
    private readonly ILogger<PaymentSettlementService> _logger;

    /// <summary>
    /// The waits before each look for a refund whose answer was lost: Razorpay may still be working on it.
    /// </summary>
    public IReadOnlyList<TimeSpan> RefundLookupDelays { get; init; } =
        [TimeSpan.Zero, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5)];

    /// <summary>For all looks together, so that a driver who waits gets an answer before the Gateway gives up.</summary>
    private static readonly TimeSpan RefundLookupLimit = TimeSpan.FromSeconds(15);

    public PaymentSettlementService(
        IPaymentRepository repo,
        IPaymentGatewayClient gateway,
        IEventPublisher publisher,
        ILogger<PaymentSettlementService> logger)
    {
        _repo      = repo;
        _gateway   = gateway;
        _publisher = publisher;
        _logger    = logger;
    }

    public async Task<SettlementOutcome> ConfirmAsync(
        PaymentEntity payment, string razorpayPaymentId, CancellationToken ct = default)
    {
        var paymentId = razorpayPaymentId.Trim();

        switch (payment.Status)
        {
            case PaymentStatus.Created:
                payment.MarkPaid(paymentId);

                // Tell the saga first (it confirms the booking), then the audit/notification event. Both are
                // stored by the save below, together with the payment (outbox): all of it, or nothing.
                await _publisher.PublishAsync(new PaymentPaidEvent(payment.BookingId, paymentId), ct);
                await _publisher.PublishAsync(ToCapturedEvent(payment), ct);
                await _repo.UpdateAsync(payment, ct);

                _logger.LogInformation(
                    "[PAYMENT] Payment {PaymentId} for booking {BookingId} captured ({RazorpayPaymentId})",
                    payment.PaymentId, payment.BookingId, paymentId);
                return new SettlementOutcome(SettlementResult.Confirmed);

            case PaymentStatus.Captured when payment.RazorpayPaymentId == paymentId:
                // Replay. Telling the saga again heals a lost message and is ignored by the saga otherwise.
                await _publisher.PublishAsync(new PaymentPaidEvent(payment.BookingId, paymentId), ct);
                await _repo.UpdateAsync(payment, ct); // stores the message
                return new SettlementOutcome(SettlementResult.AlreadyConfirmed);

            case PaymentStatus.Refunded or PaymentStatus.RefundFailed when payment.RazorpayPaymentId == paymentId:
                return new SettlementOutcome(
                    SettlementResult.RejectedAfterCancellation, payment.Status == PaymentStatus.RefundFailed);

            case PaymentStatus.Voided:
                // The booking was cancelled (or timed out) before this payment arrived. The money is
                // real, so record it and give it back.
                payment.RecordLatePayment(paymentId);
                await _repo.UpdateAsync(payment, ct);

                _logger.LogWarning(
                    "[PAYMENT] Payment {RazorpayPaymentId} arrived after booking {BookingId} was cancelled — refunding.",
                    paymentId, payment.BookingId);

                var refunded = await RefundAsync(payment, ct);
                return new SettlementOutcome(SettlementResult.RejectedAfterCancellation, RefundFailed: !refunded);

            default:
                _logger.LogWarning(
                    "[PAYMENT] Payment {PaymentId} for booking {BookingId} is '{Status}' — cannot take payment {RazorpayPaymentId}.",
                    payment.PaymentId, payment.BookingId, payment.Status, paymentId);
                return new SettlementOutcome(SettlementResult.NotPayable);
        }
    }

    public async Task<bool> RefundAsync(PaymentEntity payment, CancellationToken ct = default)
    {
        if (payment.Status != PaymentStatus.Captured)
            return payment.Status == PaymentStatus.Refunded;

        // Legacy rows were "captured" in the database only — there is no real payment to refund.
        if (string.IsNullOrWhiteSpace(payment.RazorpayPaymentId))
        {
            payment.MarkRefunded();
            await PublishRefundedAsync(payment, ct);
            await _repo.UpdateAsync(payment, ct);
            return true;
        }

        string? refundId = null;
        Exception? failure = null;
        try
        {
            refundId = await _gateway.RefundPaymentAsync(
                payment.RazorpayPaymentId, payment.AmountInPaise, payment.BookingId, ct);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            // No answer, or "already refunded" after an earlier attempt: the money may be on its way back.
            failure  = ex;
            refundId = await FindRefundAsync(payment, ex, ct);
        }

        if (refundId is null)
        {
            PaymentMetrics.RefundsFailed.Add(1);

            // Never crash the caller or retry forever: record it so someone can refund by hand.
            _logger.LogError(failure,
                "[PAYMENT] REFUND FAILED for payment {PaymentId} (booking {BookingId}, {RazorpayPaymentId}) — needs a manual refund.",
                payment.PaymentId, payment.BookingId, payment.RazorpayPaymentId);

            try
            {
                payment.MarkRefundFailed(failure?.Message ?? string.Empty);
                await _repo.UpdateAsync(payment, ct);
            }
            catch (Exception saveEx) when (saveEx is not OperationCanceledException)
            {
                _logger.LogError(saveEx,
                    "[PAYMENT] Could not record the refund failure for payment {PaymentId}.", payment.PaymentId);
            }

            return false;
        }

        _logger.LogInformation(
            "[PAYMENT] Refunded payment {PaymentId} for booking {BookingId} (refund {RefundId})",
            payment.PaymentId, payment.BookingId, refundId);

        // The refund id is in the log above even if this save fails; then the message is tried again.
        payment.MarkRefunded(refundId);
        await PublishRefundedAsync(payment, ct);
        await _repo.UpdateAsync(payment, ct);
        return true;
    }

    /// <summary>
    /// Asks Razorpay whether a refund that seemed to fail exists after all. It never sends the refund again.
    /// Null when there is none, or when Razorpay cannot say.
    /// </summary>
    private async Task<string?> FindRefundAsync(PaymentEntity payment, Exception failure, CancellationToken ct)
    {
        // After a clear answer from Razorpay one look is enough; after a lost answer it may appear a little later.
        var looks = failure is PaymentGatewayException { IsTemporary: true } ? RefundLookupDelays : [TimeSpan.Zero];

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(RefundLookupLimit);
        try
        {
            foreach (var delay in looks)
            {
                await Task.Delay(delay, limit.Token);
                try
                {
                    var refundId = await _gateway.FindRefundAsync(
                        payment.RazorpayPaymentId!, payment.AmountInPaise, limit.Token);
                    if (refundId is null)
                        continue;

                    _logger.LogWarning(failure,
                        "[PAYMENT] The refund request for payment {PaymentId} failed, but Razorpay has refund {RefundId}.",
                        payment.PaymentId, refundId);
                    return refundId;
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.LogWarning(ex,
                        "[PAYMENT] Could not look up the refunds of payment {PaymentId}.", payment.PaymentId);
                }
            }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            _logger.LogWarning("[PAYMENT] Gave up looking for a refund of payment {PaymentId}.", payment.PaymentId);
        }
        return null;
    }

    private static PaymentCapturedEvent ToCapturedEvent(PaymentEntity payment) =>
        new(payment.PaymentId, payment.BookingId, payment.Amount, payment.GatewayOrderId, DateTime.UtcNow);

    private Task PublishRefundedAsync(PaymentEntity payment, CancellationToken ct) =>
        _publisher.PublishAsync(
            new PaymentRefundedEvent(
                payment.PaymentId, payment.BookingId, payment.Amount, payment.GatewayOrderId, DateTime.UtcNow),
            ct);
}
