using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParkEase.Spot.Application.DTOs;
using ParkEase.Spot.Application.Interfaces;
using ParkEase.Spot.Domain.Enums;

namespace ParkEase.Spot.API.Controllers;

[ApiController]
[Route("api/v1/spots")]
[Produces("application/json")]
public sealed class SpotController : ControllerBase
{
    private readonly ISpotService   _service;
    private readonly IConfiguration _config;

    public SpotController(ISpotService service, IConfiguration config)
    {
        _service = service;
        _config  = config;
    }

    // ═══════════════════════════════════════════════════════════════════════════
    // CRUD
    // ═══════════════════════════════════════════════════════════════════════════

    [Authorize(Roles = "Manager")]
    [HttpPost]
    [ProducesResponseType(typeof(ApiResponse<SpotResponse>), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> Create(
        [FromBody] CreateSpotRequest request,
        CancellationToken ct)
    {
        var result = await _service.CreateAsync(
            GetCurrentUserId(), request, GetIpAddress(), ct);

        return StatusCode(StatusCodes.Status201Created,
            ApiResponse<SpotResponse>.Ok(result, "Parking spot created successfully."));
    }

    [Authorize(Roles = "Manager")]
    [HttpPost("bulk")]
    [ProducesResponseType(typeof(ApiResponse<IEnumerable<SpotResponse>>), StatusCodes.Status201Created)]
    public async Task<IActionResult> BulkCreate(
        [FromBody] BulkCreateSpotRequest request,
        CancellationToken ct)
    {
        var result = await _service.BulkCreateAsync(
            GetCurrentUserId(), request, GetIpAddress(), ct);

        return StatusCode(StatusCodes.Status201Created,
            ApiResponse<IEnumerable<SpotResponse>>.Ok(result, "Spots created successfully."));
    }

    [HttpGet("{id:guid}")]
    [ProducesResponseType(typeof(ApiResponse<SpotResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetById(Guid id, CancellationToken ct)
    {
        var result = await _service.GetByIdAsync(id, ct);
        return Ok(ApiResponse<SpotResponse>.Ok(result));
    }

    [HttpGet("lot/{lotId:guid}")]
    [ProducesResponseType(typeof(ApiResponse<IEnumerable<SpotResponse>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetByLot(Guid lotId, CancellationToken ct)
    {
        var result = await _service.GetByLotIdAsync(lotId, ct);
        return Ok(ApiResponse<IEnumerable<SpotResponse>>.Ok(result));
    }

    [Authorize(Roles = "Manager,Admin")]
    [HttpPut("{id:guid}")]
    [ProducesResponseType(typeof(ApiResponse<SpotResponse>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(
        Guid id,
        [FromBody] UpdateSpotRequest request,
        CancellationToken ct)
    {
        var isAdmin = User.IsInRole("Admin");
        var result  = await _service.UpdateAsync(id, GetCurrentUserId(), isAdmin, request, GetIpAddress(), ct);
        return Ok(ApiResponse<SpotResponse>.Ok(result, "Spot updated."));
    }

    [Authorize(Roles = "Manager,Admin")]
    [HttpPatch("{id:guid}/price")]
    [ProducesResponseType(typeof(ApiResponse<SpotResponse>), StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdatePrice(
        Guid id,
        [FromBody] UpdateSpotPriceRequest request,
        CancellationToken ct)
    {
        var isAdmin = User.IsInRole("Admin");
        var result  = await _service.UpdatePriceAsync(id, GetCurrentUserId(), isAdmin, request.PricePerHour, GetIpAddress(), ct);
        return Ok(ApiResponse<SpotResponse>.Ok(result, "Spot price updated."));
    }

    [Authorize(Roles = "Manager,Admin")]
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        var isAdmin = User.IsInRole("Admin");
        await _service.DeleteAsync(id, GetCurrentUserId(), isAdmin, GetIpAddress(), ct);
        return Ok(ApiResponse<object>.Ok(new { }, "Spot deleted."));
    }

    // ═══════════════════════════════════════════════════════════════════════════
    // Availability Queries
    // ═══════════════════════════════════════════════════════════════════════════

    [HttpGet("lot/{lotId:guid}/available")]
    [ProducesResponseType(typeof(ApiResponse<IEnumerable<SpotResponse>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAvailable(
        Guid          lotId,
        [FromQuery] SpotType?    spotType    = null,
        [FromQuery] VehicleType? vehicleType = null,
        [FromQuery] bool?        isEV        = null,
        [FromQuery] bool?        isHandicapped = null,
        CancellationToken ct = default)
    {
        var result = await _service.GetAvailableAsync(lotId, spotType, vehicleType, isEV, isHandicapped, ct);
        return Ok(ApiResponse<IEnumerable<SpotResponse>>.Ok(result));
    }

    [HttpGet("lot/{lotId:guid}/available/count")]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAvailableCount(Guid lotId, CancellationToken ct)
    {
        var count = await _service.GetAvailableCountAsync(lotId, ct);
        return Ok(ApiResponse<object>.Ok(new { lotId, availableCount = count }));
    }

    // ═══════════════════════════════════════════════════════════════════════════
    // Status Transitions (internal — called by Booking Service)
    // ═══════════════════════════════════════════════════════════════════════════

    [HttpPut("/internal/spots/{id:guid}/reserve")]
    [ProducesResponseType(typeof(ApiResponse<SpotResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Reserve(
        Guid id,
        [FromHeader(Name = "X-Internal-Key")] string? serviceKey,
        CancellationToken ct)
    {
        ValidateInternalKey(serviceKey);
        var actorId = GetActorIdFromHeader();
        var result  = await _service.ReserveAsync(id, actorId, GetBookingIdFromHeader(), GetIpAddress(), ct);
        return Ok(ApiResponse<SpotResponse>.Ok(result, "Spot reserved."));
    }

    [HttpPut("/internal/spots/{id:guid}/occupy")]
    [ProducesResponseType(typeof(ApiResponse<SpotResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Occupy(
        Guid id,
        [FromHeader(Name = "X-Internal-Key")] string? serviceKey,
        CancellationToken ct)
    {
        ValidateInternalKey(serviceKey);
        var actorId = GetActorIdFromHeader();
        var result  = await _service.OccupyAsync(id, actorId, GetBookingIdFromHeader(), GetIpAddress(), ct);
        return Ok(ApiResponse<SpotResponse>.Ok(result, "Spot occupied."));
    }

    [HttpPut("/internal/spots/{id:guid}/release")]
    [ProducesResponseType(typeof(ApiResponse<SpotResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Release(
        Guid id,
        [FromHeader(Name = "X-Internal-Key")] string? serviceKey,
        CancellationToken ct)
    {
        ValidateInternalKey(serviceKey);
        var actorId = GetActorIdFromHeader();
        var result  = await _service.ReleaseAsync(id, actorId, GetBookingIdFromHeader(), GetIpAddress(), ct);

        return result.Outcome switch
        {
            SpotReleaseOutcome.NotHeld          => Conflict(ApiResponse<SpotResponse>.Fail(SpotReleaseResult.NotHeldMessage)),
            SpotReleaseOutcome.AlreadyAvailable => Ok(ApiResponse<SpotResponse>.Ok(result.Spot, "Spot is already available.")),
            _                                   => Ok(ApiResponse<SpotResponse>.Ok(result.Spot, "Spot released."))
        };
    }

    // ── Helpers ────────────────────────────────────────────────────────────────

    private Guid GetCurrentUserId()
    {
        var sub = User.FindFirstValue(ClaimTypes.NameIdentifier)
               ?? User.FindFirstValue("sub")
               ?? throw new UnauthorizedAccessException("Invalid token: user ID missing.");

        return Guid.Parse(sub);
    }

    /// <summary>
    /// For internal endpoints (Reserve/Occupy/Release), the actor is the end-user
    /// whose booking triggered the transition — passed via X-Actor-Id header.
    /// Falls back to Guid.Empty with a logged warning if absent.
    /// </summary>
    private Guid GetActorIdFromHeader()
    {
        var raw = Request.Headers["X-Actor-Id"].FirstOrDefault();

        if (raw is not null && Guid.TryParse(raw, out var actorId))
            return actorId;

        // Log warning happens in service — return empty for audit trail
        return Guid.Empty;
    }

    /// <summary>
    /// Optional X-Booking-Id header (the REST twin of the gRPC booking_id field). Absent or empty means
    /// no booking: Reserve records no holder, and Occupy and Release are unguarded (admin or repair use).
    /// </summary>
    private Guid? GetBookingIdFromHeader()
    {
        var raw = Request.Headers["X-Booking-Id"].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(raw)) return null;
        if (!Guid.TryParse(raw, out var bookingId))
            throw new ArgumentException("X-Booking-Id is not a valid GUID.");
        return bookingId;
    }

    private void ValidateInternalKey(string? providedKey)
    {
        var expected = _config["InternalApi:ServiceKey"];

        if (string.IsNullOrWhiteSpace(expected) || providedKey != expected)
            throw new UnauthorizedAccessException("Invalid internal service key.");
    }

    private string? GetIpAddress()
        => HttpContext.Connection.RemoteIpAddress?.ToString();
}
