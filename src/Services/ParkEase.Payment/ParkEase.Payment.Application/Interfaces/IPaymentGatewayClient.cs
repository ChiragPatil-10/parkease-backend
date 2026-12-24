namespace ParkEase.Payment.Application.Interfaces;

/// <summary>A payment as Razorpay reports it (GET /v1/payments/{id}).</summary>
public sealed record GatewayPayment(
    string Id,
    string? OrderId,
    string Status,
    long    AmountInPaise,
    string  Currency);

/// <summary>The gateway could not be reached or answered with an error. Safe for the caller to retry.</summary>
public sealed class PaymentGatewayException : Exception
{
    public PaymentGatewayException(string message, Exception? inner = null) : base(message, inner) { }
}

public interface IPaymentGatewayClient
{
    /// <summary>
    /// Creates a real Razorpay test-mode order via the Orders API and returns the
    /// resulting razorpay_order_id. Throws on any gateway/network/validation
    /// failure — callers (the BookingCreatedEvent consumer) are expected to catch
    /// and translate that into a PaymentFailedEvent.
    /// </summary>
    Task<string> CreateOrderAsync(Guid bookingId, decimal amount, CancellationToken ct = default);

    /// <summary>Fetches a payment from Razorpay. Throws <see cref="PaymentGatewayException"/> on any failure.</summary>
    Task<GatewayPayment> GetPaymentAsync(string razorpayPaymentId, CancellationToken ct = default);

    /// <summary>
    /// Refunds <paramref name="amountInPaise"/> of a captured payment and returns the refund id.
    /// Throws <see cref="PaymentGatewayException"/> on any failure.
    /// </summary>
    Task<string> RefundPaymentAsync(
        string razorpayPaymentId, long amountInPaise, Guid bookingId, CancellationToken ct = default);
}
