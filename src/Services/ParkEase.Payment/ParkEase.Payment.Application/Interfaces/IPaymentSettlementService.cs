using ParkEase.Payment.Domain.Entities;

namespace ParkEase.Payment.Application.Interfaces;

public enum SettlementResult
{
    /// <summary>The payment was recorded and the booking told to confirm.</summary>
    Confirmed,
    /// <summary>The same payment was already recorded (replay); the booking was told again, harmlessly.</summary>
    AlreadyConfirmed,
    /// <summary>The booking was already cancelled; the payment was recorded and refunded (or the refund was flagged).</summary>
    RejectedAfterCancellation,
    /// <summary>This payment cannot take a payment (failed, legacy, or a different payment was already recorded).</summary>
    NotPayable
}

public sealed record SettlementOutcome(SettlementResult Result, bool RefundFailed = false);

/// <summary>
/// The one place that moves a payment to Captured or Refunded. Shared by the verify
/// endpoint, the webhook and the cancellation consumer so they cannot disagree.
/// </summary>
public interface IPaymentSettlementService
{
    /// <summary>
    /// Records a payment the caller has already proven genuine (valid signature, and for the verify
    /// endpoint a Razorpay fetch). Idempotent.
    /// </summary>
    Task<SettlementOutcome> ConfirmAsync(
        PaymentEntity payment, string razorpayPaymentId, CancellationToken ct = default);

    /// <summary>
    /// Refunds a Captured payment through Razorpay. When the request fails, it first asks Razorpay whether the
    /// refund exists after all. Never throws for a gateway failure: it logs it and leaves the payment as RefundFailed. Returns true when the payment ended up Refunded.
    /// </summary>
    Task<bool> RefundAsync(PaymentEntity payment, CancellationToken ct = default);
}
