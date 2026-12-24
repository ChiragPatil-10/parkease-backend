using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParkEase.Payment.Application.DTOs;
using ParkEase.Payment.Application.Services;

namespace ParkEase.Payment.API.Controllers;

/// <summary>
/// Payments are created by events. The only write endpoint is <c>POST verify</c>, where the driver
/// confirms a Razorpay Checkout payment; the Razorpay webhook lives in <see cref="WebhookController"/>.
/// </summary>
[ApiController]
[Route("api/payments")]
[Produces("application/json")]
[Authorize]
public sealed class PaymentController : ControllerBase
{
    private readonly PaymentService _service;

    public PaymentController(PaymentService service)
    {
        _service = service;
    }

    /// <summary>A driver sees their own payment, a manager those of their own lots, an admin any.</summary>
    [HttpGet("booking/{bookingId:guid}")]
    [ProducesResponseType(typeof(ApiResponse<PaymentResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> GetByBooking(Guid bookingId, CancellationToken ct)
    {
        var result = await _service.GetByBookingIdAsync(
            bookingId, GetCurrentUserId(), GetViewer(), ct);

        return Ok(ApiResponse<PaymentResponse>.Ok(result));
    }

    /// <summary>
    /// Driver confirms a payment made in Razorpay Checkout. Idempotent. The booking becomes
    /// Confirmed shortly after (asynchronously) — poll GET /api/bookings/{id}.
    /// </summary>
    [Authorize(Roles = "Driver")]
    [HttpPost("verify")]
    [ProducesResponseType(typeof(ApiResponse<PaymentResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType(StatusCodes.Status502BadGateway)]
    public async Task<IActionResult> Verify([FromBody] VerifyPaymentRequest request, CancellationToken ct)
    {
        var result = await _service.VerifyAsync(request, GetCurrentUserId(), ct);
        return Ok(ApiResponse<PaymentResponse>.Ok(result, "Payment confirmed."));
    }

    /// <summary>Manager (payments of their own lots) or Admin (any).</summary>
    [Authorize(Roles = "Manager,Admin")]
    [HttpGet("{id:guid}")]
    [ProducesResponseType(typeof(ApiResponse<PaymentResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> GetById(Guid id, CancellationToken ct)
    {
        var result = await _service.GetByIdAsync(id, GetCurrentUserId(), GetViewer(), ct);
        return Ok(ApiResponse<PaymentResponse>.Ok(result));
    }

    // ── Helpers ────────────────────────────────────────────────────────────────

    private Guid GetCurrentUserId()
    {
        var sub = User.FindFirstValue(ClaimTypes.NameIdentifier)
               ?? User.FindFirstValue("sub")
               ?? throw new UnauthorizedAccessException("Invalid token: user ID missing.");

        return Guid.Parse(sub);
    }

    private PaymentViewer GetViewer() =>
        User.IsInRole("Admin")   ? PaymentViewer.Admin :
        User.IsInRole("Manager") ? PaymentViewer.Manager : PaymentViewer.Driver;
}
