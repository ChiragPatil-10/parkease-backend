namespace ParkEase.Payment.Domain.Enums;

public enum PaymentStatus
{
    /// <summary>Legacy: a Razorpay order was created and the booking confirmed without any payment. Existing rows only.</summary>
    Held,
    /// <summary>The driver has paid; the money was captured by Razorpay.</summary>
    Captured,
    /// <summary>Cancelled before any payment was received.</summary>
    Voided,
    /// <summary>A captured payment was refunded.</summary>
    Refunded,
    /// <summary>Order creation failed; there is nothing to pay.</summary>
    Failed,
    /// <summary>A Razorpay order exists and is waiting for the driver to pay.</summary>
    Created,
    /// <summary>A refund is due but the Razorpay refund call failed; needs a manual refund.</summary>
    RefundFailed
}
