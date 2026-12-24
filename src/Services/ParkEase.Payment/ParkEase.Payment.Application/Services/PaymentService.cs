using ParkEase.Payment.Application.DTOs;
using ParkEase.Payment.Application.Interfaces;
using ParkEase.Payment.Application.Options;
using ParkEase.Payment.Application.Security;
using ParkEase.Payment.Domain.Entities;
using ParkEase.Payment.Domain.Enums;

namespace ParkEase.Payment.Application.Services;

public sealed class PaymentService
{
    private readonly IPaymentRepository        _repo;
    private readonly IPaymentGatewayClient     _gateway;
    private readonly IPaymentSettlementService _settlement;
    private readonly RazorpayOptions           _razorpay;

    public PaymentService(
        IPaymentRepository repo,
        IPaymentGatewayClient gateway,
        IPaymentSettlementService settlement,
        RazorpayOptions razorpay)
    {
        _repo       = repo;
        _gateway    = gateway;
        _settlement = settlement;
        _razorpay   = razorpay;
    }

    /// <summary>
    /// Driver-facing lookup by booking. Managers/Admins may view any payment;
    /// a Driver may only view their own.
    /// </summary>
    public async Task<PaymentResponse> GetByBookingIdAsync(
        Guid bookingId,
        Guid requesterId,
        bool requesterIsPrivileged,
        CancellationToken ct = default)
    {
        var payment = await _repo.GetByBookingIdAsync(bookingId, ct)
            ?? throw new KeyNotFoundException($"No payment found for booking '{bookingId}'.");

        if (!requesterIsPrivileged && payment.DriverId != requesterId)
            throw new UnauthorizedAccessException("You do not own this payment.");

        return ToResponse(payment, includeRawFailureReason: requesterIsPrivileged);
    }

    /// <summary>Manager/Admin-only lookup by payment id — enforced at the controller via [Authorize(Roles=...)].</summary>
    public async Task<PaymentResponse> GetByIdAsync(Guid paymentId, CancellationToken ct = default)
    {
        var payment = await _repo.GetByIdAsync(paymentId, ct)
            ?? throw new KeyNotFoundException($"Payment '{paymentId}' not found.");

        return ToResponse(payment, includeRawFailureReason: true);
    }

    /// <summary>
    /// Confirms a payment the driver made in Razorpay Checkout. Checks, in order: the booking's
    /// payment exists and belongs to the caller, the order id matches, the HMAC signature is valid,
    /// and Razorpay itself reports the payment as captured for the right order, amount and currency.
    /// Any failure changes nothing. Safe to call repeatedly.
    /// </summary>
    public async Task<PaymentResponse> VerifyAsync(
        VerifyPaymentRequest request, Guid requesterId, CancellationToken ct = default)
    {
        if (request.BookingId == Guid.Empty)
            throw new ArgumentException("BookingId is required.");

        var payment = await _repo.GetByBookingIdAsync(request.BookingId, ct)
            ?? throw new KeyNotFoundException($"No payment found for booking '{request.BookingId}'.");

        if (payment.DriverId != requesterId)
            throw new UnauthorizedAccessException("You do not own this payment.");

        var orderId   = request.RazorpayOrderId.Trim();
        var paymentId = request.RazorpayPaymentId.Trim();

        if (!string.Equals(orderId, payment.GatewayOrderId, StringComparison.Ordinal))
            throw new ArgumentException("The order does not belong to this booking.");

        if (string.IsNullOrWhiteSpace(_razorpay.KeySecret))
            throw new PaymentGatewayException("Payment verification is not configured.");

        if (!RazorpaySignature.IsValidPaymentSignature(_razorpay.KeySecret, orderId, paymentId, request.RazorpaySignature))
            throw new ArgumentException("Invalid payment signature.");

        // A replay of a payment we already recorded needs no second trip to Razorpay.
        var alreadyRecorded =
            payment.RazorpayPaymentId == paymentId &&
            payment.Status is PaymentStatus.Captured or PaymentStatus.Refunded or PaymentStatus.RefundFailed;

        if (!alreadyRecorded)
        {
            // PaymentGatewayException propagates (502) — nothing has been changed, the client can retry.
            var gatewayPayment = await _gateway.GetPaymentAsync(paymentId, ct);
            EnsureGatewayPaymentMatches(payment, paymentId, gatewayPayment);
        }

        var outcome = await _settlement.ConfirmAsync(payment, paymentId, ct);

        return outcome.Result switch
        {
            SettlementResult.Confirmed or SettlementResult.AlreadyConfirmed => ToResponse(payment, includeRawFailureReason: false), // drivers only
            SettlementResult.RejectedAfterCancellation => throw new InvalidOperationException(
                outcome.RefundFailed
                    ? "This booking was cancelled before your payment arrived. The automatic refund failed; support will refund you manually."
                    : "This booking was cancelled before your payment arrived. Your payment has been refunded."),
            _ => throw new InvalidOperationException("This booking can no longer accept a payment.")
        };
    }

    private static void EnsureGatewayPaymentMatches(PaymentEntity payment, string paymentId, GatewayPayment gateway)
    {
        if (!string.Equals(gateway.Id, paymentId, StringComparison.Ordinal) ||
            !string.Equals(gateway.OrderId, payment.GatewayOrderId, StringComparison.Ordinal))
            throw new InvalidOperationException("The payment does not belong to this booking's order.");

        if (!string.Equals(gateway.Status, "captured", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("The payment has not been captured yet.");

        if (gateway.AmountInPaise != payment.AmountInPaise ||
            !string.Equals(gateway.Currency, PaymentEntity.CurrencyCode, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("The paid amount does not match the booking.");
    }

    /// <summary>
    /// What a driver is allowed to see in failureReason: a fixed message chosen from the status,
    /// never the raw exception text stored on the entity.
    /// </summary>
    private static string? DriverSafeFailureReason(PaymentStatus status) => status switch
    {
        PaymentStatus.Failed       => "Payment could not be set up.",
        PaymentStatus.RefundFailed => "Your refund could not be completed automatically.",
        _                          => null
    };

    private PaymentResponse ToResponse(PaymentEntity payment, bool includeRawFailureReason) =>
        new(
            payment.PaymentId,
            payment.BookingId,
            payment.DriverId,
            payment.Amount,
            payment.Status.ToString(),
            payment.GatewayOrderId,
            includeRawFailureReason ? payment.FailureReason : DriverSafeFailureReason(payment.Status),
            payment.CreatedAt,
            payment.UpdatedAt,
            _razorpay.KeyId,
            payment.AmountInPaise,
            PaymentEntity.CurrencyCode,
            payment.RazorpayPaymentId,
            payment.PaidAt);
}
