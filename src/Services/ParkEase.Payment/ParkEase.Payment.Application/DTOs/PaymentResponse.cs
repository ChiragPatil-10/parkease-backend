namespace ParkEase.Payment.Application.DTOs;

public sealed record PaymentResponse(
    Guid      PaymentId,
    Guid      BookingId,
    Guid      DriverId,
    decimal   Amount,
    string    Status,
    string    GatewayOrderId,
    string?   FailureReason,
    DateTime  CreatedAt,
    DateTime  UpdatedAt,
    string    RazorpayKeyId,
    long      AmountInPaise,
    string    Currency,
    string?   RazorpayPaymentId,
    DateTime? PaidAt);
