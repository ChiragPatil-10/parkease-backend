using ParkEase.Payment.Domain.Enums;

namespace ParkEase.Payment.Domain.Entities;

/// <summary>
/// The payment aggregate — one per booking. Behavior methods enforce valid status
/// transitions but contain no orchestration logic (no HTTP calls, no event
/// publishing); the consumers and the settlement service in Infrastructure own the
/// workflow, the entity owns its own invariants. Mirrors the pattern established by
/// BookingEntity.
///
/// Prepay flow:  Created → Captured → Refunded (or RefundFailed)
///               Created → Voided        (booking cancelled / timed out, nothing paid)
///               Voided  → Captured → Refunded   (a payment that arrives after the cancellation)
/// Legacy flow:  Held → Captured → Refunded, Held → Voided   (rows created before prepay)
/// </summary>
public sealed class PaymentEntity
{
    public const string CurrencyCode = "INR";

    public Guid          PaymentId         { get; private set; }
    public Guid          BookingId         { get; private set; }
    public Guid          DriverId          { get; private set; }
    public decimal       Amount            { get; private set; }
    public PaymentStatus Status            { get; private set; }
    public string        GatewayOrderId    { get; private set; } = string.Empty;
    public string?       RazorpayPaymentId { get; private set; }
    public string?       RefundId          { get; private set; }
    public DateTime?     PaidAt            { get; private set; }
    public string?       FailureReason     { get; private set; }
    public uint          XMin              { get; private set; } // PostgreSQL xmin concurrency token
    public DateTime      CreatedAt         { get; private set; }
    public DateTime      UpdatedAt         { get; private set; }

    /// <summary>Razorpay amounts are in paise.</summary>
    public long AmountInPaise => (long)Math.Round(Amount * 100m, MidpointRounding.AwayFromZero);

    private PaymentEntity() { }

    /// <summary>Successful path — a Razorpay order was created and is waiting to be paid.</summary>
    public static PaymentEntity Create(
        Guid    bookingId,
        Guid    driverId,
        decimal amount,
        string  gatewayOrderId)
    {
        if (bookingId == Guid.Empty)
            throw new ArgumentException("BookingId is required.");
        if (driverId == Guid.Empty)
            throw new ArgumentException("DriverId is required.");
        if (amount < 0)
            throw new ArgumentException("Amount cannot be negative.");
        if (string.IsNullOrWhiteSpace(gatewayOrderId))
            throw new ArgumentException("GatewayOrderId is required.");

        var now = DateTime.UtcNow;
        return new PaymentEntity
        {
            PaymentId      = Guid.NewGuid(),
            BookingId      = bookingId,
            DriverId       = driverId,
            Amount         = amount,
            Status         = PaymentStatus.Created,
            GatewayOrderId = gatewayOrderId.Trim(),
            CreatedAt      = now,
            UpdatedAt      = now
        };
    }

    /// <summary>
    /// Failure path — Razorpay order creation failed (gateway error, network, or
    /// validation). Persisted as Failed (rather than not persisted at all) so the
    /// GET endpoints have something to show the driver.
    /// </summary>
    public static PaymentEntity CreateFailed(
        Guid    bookingId,
        Guid    driverId,
        decimal amount,
        string  reason)
    {
        if (bookingId == Guid.Empty)
            throw new ArgumentException("BookingId is required.");
        if (driverId == Guid.Empty)
            throw new ArgumentException("DriverId is required.");

        var now = DateTime.UtcNow;
        return new PaymentEntity
        {
            PaymentId      = Guid.NewGuid(),
            BookingId      = bookingId,
            DriverId       = driverId,
            Amount         = amount,
            Status         = PaymentStatus.Failed,
            GatewayOrderId = string.Empty,
            FailureReason  = string.IsNullOrWhiteSpace(reason) ? "Unknown gateway failure." : reason.Trim(),
            CreatedAt      = now,
            UpdatedAt      = now
        };
    }

    /// <summary>The driver paid and Razorpay captured the money.</summary>
    public void MarkPaid(string razorpayPaymentId)
    {
        if (Status != PaymentStatus.Created)
            throw new InvalidOperationException($"Cannot record a payment on a payment in status '{Status}'.");

        Capture(razorpayPaymentId);
    }

    /// <summary>
    /// A payment that arrived after the booking was cancelled (the payment was already
    /// Voided). The money is real, so it is recorded as Captured and then refunded.
    /// </summary>
    public void RecordLatePayment(string razorpayPaymentId)
    {
        if (Status != PaymentStatus.Voided)
            throw new InvalidOperationException($"Cannot record a late payment on a payment in status '{Status}'.");

        Capture(razorpayPaymentId);
    }

    private void Capture(string razorpayPaymentId)
    {
        if (string.IsNullOrWhiteSpace(razorpayPaymentId))
            throw new ArgumentException("RazorpayPaymentId is required.");

        var now = DateTime.UtcNow;
        Status            = PaymentStatus.Captured;
        RazorpayPaymentId = razorpayPaymentId.Trim();
        PaidAt            = now;
        UpdatedAt         = now;
    }

    /// <summary>Legacy: booking completed — capture the held amount (rows created before prepay).</summary>
    public void MarkCaptured()
    {
        if (Status != PaymentStatus.Held)
            throw new InvalidOperationException($"Cannot capture a payment in status '{Status}'.");

        Status    = PaymentStatus.Captured;
        UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>Booking cancelled before payment — no funds were ever taken.</summary>
    public void MarkVoided()
    {
        if (Status is not (PaymentStatus.Created or PaymentStatus.Held))
            throw new InvalidOperationException($"Cannot void a payment in status '{Status}'.");

        Status    = PaymentStatus.Voided;
        UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>
    /// A captured payment was refunded. <paramref name="refundId"/> is null for legacy rows
    /// that never had a real gateway payment.
    /// </summary>
    public void MarkRefunded(string? refundId = null)
    {
        if (Status is not (PaymentStatus.Captured or PaymentStatus.RefundFailed))
            throw new InvalidOperationException($"Cannot refund a payment in status '{Status}'.");

        Status        = PaymentStatus.Refunded;
        RefundId      = string.IsNullOrWhiteSpace(refundId) ? null : refundId.Trim();
        FailureReason = null;
        UpdatedAt     = DateTime.UtcNow;
    }

    /// <summary>The refund call to Razorpay failed — the payment stays visible for a manual refund.</summary>
    public void MarkRefundFailed(string reason)
    {
        if (Status != PaymentStatus.Captured)
            throw new InvalidOperationException($"Cannot record a refund failure on a payment in status '{Status}'.");

        Status        = PaymentStatus.RefundFailed;
        FailureReason = Truncate(string.IsNullOrWhiteSpace(reason) ? "Refund failed." : reason.Trim(), 500);
        UpdatedAt     = DateTime.UtcNow;
    }

    public void MarkFailed(string reason)
    {
        if (Status is not (PaymentStatus.Held or PaymentStatus.Created))
            throw new InvalidOperationException($"Cannot fail a payment in status '{Status}'.");
        if (string.IsNullOrWhiteSpace(reason))
            throw new ArgumentException("Failure reason is required.");

        Status        = PaymentStatus.Failed;
        FailureReason = Truncate(reason.Trim(), 500);
        UpdatedAt     = DateTime.UtcNow;
    }

    private static string Truncate(string value, int max) =>
        value.Length <= max ? value : value[..max];
}
