using System.ComponentModel.DataAnnotations;

namespace ParkEase.Payment.Application.DTOs;

/// <summary>The three values Razorpay Checkout hands back to the browser, plus the booking being paid.</summary>
public sealed class VerifyPaymentRequest
{
    [Required] public Guid   BookingId         { get; init; }
    [Required, StringLength(100)] public string RazorpayPaymentId { get; init; } = string.Empty;
    [Required, StringLength(100)] public string RazorpayOrderId   { get; init; } = string.Empty;
    [Required, StringLength(200)] public string RazorpaySignature { get; init; } = string.Empty;
}
