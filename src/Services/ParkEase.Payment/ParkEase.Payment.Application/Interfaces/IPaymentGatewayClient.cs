namespace ParkEase.Payment.Application.Interfaces;

/// <summary>A payment as Razorpay reports it (GET /v1/payments/{id}).</summary>
public sealed record GatewayPayment(
    string Id,
    string? OrderId,
    string Status,
    long    AmountInPaise,
    string  Currency);

/// <summary>
/// The gateway could not be reached or answered with an error. <see cref="IsTemporary"/> is true for a network
/// problem, a timeout, HTTP 429 and HTTP 5xx: the same request may work a moment later. It says nothing about
/// whether the request was carried out, so a refund must never be repeated because of it.
/// </summary>
public sealed class PaymentGatewayException : Exception
{
    public PaymentGatewayException(string message, Exception? inner = null, bool isTemporary = false)
        : base(message, inner) => IsTemporary = isTemporary;

    public bool IsTemporary { get; }
}

public interface IPaymentGatewayClient
{
    /// <summary>
    /// Creates a real Razorpay test-mode order via the Orders API and returns the
    /// resulting razorpay_order_id. Throws <see cref="PaymentGatewayException"/> on any failure.
    /// Asking twice is harmless: an order nobody pays costs nothing, and only the stored one is shown to the driver.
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

    /// <summary>
    /// The id of a refund that already returned at least <paramref name="amountInPaise"/> of this payment, or null
    /// when Razorpay has none. Only reads. Throws <see cref="PaymentGatewayException"/> on any failure.
    /// </summary>
    Task<string?> FindRefundAsync(string razorpayPaymentId, long amountInPaise, CancellationToken ct = default);
}
