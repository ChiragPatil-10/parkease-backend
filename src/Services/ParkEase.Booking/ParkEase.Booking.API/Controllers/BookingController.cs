using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParkEase.Booking.Application.DTOs;
using ParkEase.Booking.Application.Interfaces;
using ParkEase.ServiceDefaults;

namespace ParkEase.Booking.API.Controllers;

[ApiController]
[Route("api/bookings")]
[Produces("application/json")]
public sealed class BookingController : ControllerBase
{
    private readonly IBookingService _service;

    public BookingController(IBookingService service)
    {
        _service = service;
    }

    // ═══════════════════════════════════════════════════════════════════════════
    // Driver-facing
    // ═══════════════════════════════════════════════════════════════════════════

    [Authorize(Roles = "Driver")]
    [HttpPost]
    [ProducesResponseType(typeof(ApiResponse<BookingResponse>), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> Create(
        [FromBody] CreateBookingRequest request,
        CancellationToken ct)
    {
        var (result, wasReplay) = await _service.CreateAsync(GetCurrentUserId(), request, ct);

        if (wasReplay)
            Response.Headers["X-Idempotent-Replay"] = "true";

        return StatusCode(StatusCodes.Status201Created,
            ApiResponse<BookingResponse>.Ok(result, "Booking created — confirmation pending."));
    }

    [Authorize(Roles = "Driver")]
    [HttpGet("my")]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<BookingResponse>>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> GetMy(
        [FromQuery] string? status,
        CancellationToken ct,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20)
    {
        var result = await _service.GetByDriverAsync(GetCurrentUserId(), status, page, pageSize, ct);
        return Ok(ApiResponse<IReadOnlyList<BookingResponse>>.Ok(result));
    }

    [Authorize(Roles = "Driver")]
    [HttpGet("{id:guid}")]
    [ProducesResponseType(typeof(ApiResponse<BookingResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetById(Guid id, CancellationToken ct)
    {
        var result = await _service.GetByIdAsync(id, GetCurrentUserId(), ct);
        return Ok(ApiResponse<BookingResponse>.Ok(result));
    }

    [Authorize(Roles = "Manager")]
    [HttpGet("lot/{lotId:guid}")]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<ManagerLotBookingResponse>>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetByLot(
        Guid lotId,
        [FromQuery] string? status,
        CancellationToken ct,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20)
    {
        var result = await _service.GetByLotAsync(lotId, GetCurrentUserId(), status, page, pageSize, ct);
        return Ok(ApiResponse<IReadOnlyList<ManagerLotBookingResponse>>.Ok(result));
    }

    /// <summary>
    /// Synchronous, in-the-moment transition — calls Spot Service directly (not via
    /// the saga), so a failure here returns an error to the caller immediately.
    /// </summary>
    [Authorize(Roles = "Driver")]
    [HttpPost("{id:guid}/checkin")]
    [ProducesResponseType(typeof(ApiResponse<BookingResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CheckIn(Guid id, CancellationToken ct)
    {
        var result = await _service.CheckInAsync(id, GetCurrentUserId(), ct);
        return Ok(ApiResponse<BookingResponse>.Ok(result, "Checked in."));
    }

    /// <summary>Triggers the saga's completion path (Completing → Completed).</summary>
    [Authorize(Roles = "Driver")]
    [HttpPost("{id:guid}/checkout")]
    [ProducesResponseType(typeof(ApiResponse<BookingResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CheckOut(Guid id, CancellationToken ct)
    {
        var result = await _service.CheckOutAsync(id, GetCurrentUserId(), ct);
        return Ok(ApiResponse<BookingResponse>.Ok(result, "Checkout in progress."));
    }

    /// <summary>Triggers the saga's cancellation/compensation path.</summary>
    [Authorize(Roles = "Driver")]
    [HttpPost("{id:guid}/cancel")]
    [ProducesResponseType(typeof(ApiResponse<BookingResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Cancel(
        Guid id,
        [FromBody(EmptyBodyBehavior = Microsoft.AspNetCore.Mvc.ModelBinding.EmptyBodyBehavior.Allow)]
        CancelBookingRequest? request,
        CancellationToken ct)
    {
        var result = await _service.CancelAsync(id, GetCurrentUserId(), request?.Reason, ct);
        return Ok(ApiResponse<BookingResponse>.Ok(result, "Cancellation in progress."));
    }

    // ═══════════════════════════════════════════════════════════════════════════
    // Internal — called by Vehicle Service
    // ═══════════════════════════════════════════════════════════════════════════

    [HttpGet("/internal/bookings/vehicle/{vehicleId:guid}/active-count")]
    [ProducesResponseType(typeof(ApiResponse<ActiveBookingsCheck>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> ActiveCountInternal(
        Guid vehicleId,
        [FromHeader(Name = "X-Internal-Key")] string? serviceKey,
        [FromServices] IConfiguration config,
        CancellationToken ct)
    {
        ValidateInternalKey(serviceKey, config);
        var result = await _service.CheckActiveBookingsAsync(vehicleId, ct);
        return Ok(ApiResponse<ActiveBookingsCheck>.Ok(result));
    }

    // ── Helpers ────────────────────────────────────────────────────────────────

    private Guid GetCurrentUserId()
    {
        var sub = User.FindFirstValue(ClaimTypes.NameIdentifier)
               ?? User.FindFirstValue("sub")
               ?? throw new UnauthorizedAccessException("Invalid token: user ID missing.");

        return Guid.Parse(sub);
    }

    private static void ValidateInternalKey(string? providedKey, IConfiguration config)
    {
        if (!InternalKey.Matches(config[InternalKey.ConfigKey], providedKey))
            throw new UnauthorizedAccessException("Invalid internal service key.");
    }
}
