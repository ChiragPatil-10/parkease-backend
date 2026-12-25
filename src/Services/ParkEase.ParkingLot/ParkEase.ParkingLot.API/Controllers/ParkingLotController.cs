using System.Security.Claims;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using ParkEase.ParkingLot.Application.DTOs;
using ParkEase.ParkingLot.Application.Interfaces;
using ParkEase.ServiceDefaults;

namespace ParkEase.ParkingLot.API.Controllers;

[ApiController]
[Route("api/v1/lots")]
[Produces("application/json")]
public sealed class ParkingLotController : ControllerBase
{
    private readonly IParkingLotService _service;
    private readonly IConfiguration     _config;

    public ParkingLotController(IParkingLotService service, IConfiguration config)
    {
        _service = service;
        _config  = config;
    }

    // ═══════════════════════════════════════════════════════════════════════
    // CRUD
    // ═══════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Create a parking lot. The backend automatically geocodes the address
    /// to latitude/longitude using OpenStreetMap Nominatim — you do NOT
    /// need to provide coordinates.
    /// </summary>
    [Authorize(Roles = "Manager")]
    [HttpPost]
    [ProducesResponseType(typeof(ApiResponse<LotResponse>), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Create(
        [FromBody] CreateLotRequest request,
        CancellationToken ct)
    {
        var managerId = GetCurrentUserId();
        var result    = await _service.CreateAsync(managerId, request, ct);

        return StatusCode(StatusCodes.Status201Created,
            ApiResponse<LotResponse>.Ok(result,
                "Parking lot created and approved. Coordinates resolved automatically."));
    }

    [HttpGet("{id:guid}")]
    [ProducesResponseType(typeof(ApiResponse<LotResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetById(Guid id, CancellationToken ct)
    {
        // No sign-in needed, but a manager or admin who is signed in sees more.
        Guid? visitor = User.Identity?.IsAuthenticated == true ? GetCurrentUserId() : null;
        var result = await _service.GetForVisitorAsync(id, visitor, User.IsInRole("Admin"), ct);
        return Ok(ApiResponse<LotResponse>.Ok(result));
    }

    [Authorize(Roles = "Manager")]
    [HttpPut("{id:guid}")]
    [ProducesResponseType(typeof(ApiResponse<LotResponse>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(
        Guid id,
        [FromBody] UpdateLotRequest request,
        CancellationToken ct)
    {
        var result = await _service.UpdateAsync(id, GetCurrentUserId(), request, ct);
        return Ok(ApiResponse<LotResponse>.Ok(result,
            "Parking lot updated. Coordinates re-resolved if address changed."));
    }

    /// <summary>
    /// Deletes a lot that has no active booking (409 otherwise). The row is kept as archived, so past bookings
    /// and payments still make sense; no endpoint shows it any more.
    /// </summary>
    [Authorize(Roles = "Manager,Admin")]
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        var isAdmin = User.IsInRole("Admin");
        await _service.DeleteAsync(id, GetCurrentUserId(), isAdmin, ct);

        return Ok(ApiResponse<object>.Ok(new { }, "Parking lot deleted."));
    }

    // ═══════════════════════════════════════════════════════════════════════
    // Status
    // ═══════════════════════════════════════════════════════════════════════

    [Authorize(Roles = "Manager")]
    [HttpPut("{id:guid}/toggle-open")]
    public async Task<IActionResult> ToggleOpen(Guid id, CancellationToken ct)
    {
        var result = await _service.ToggleOpenAsync(id, GetCurrentUserId(), ct);
        return Ok(ApiResponse<LotResponse>.Ok(result));
    }

    [Authorize(Roles = "Admin")]
    [HttpPut("{id:guid}/approve")]
    public async Task<IActionResult> Approve(
        Guid id,
        [FromBody] ApproveLotRequest request,
        CancellationToken ct)
    {
        var result = await _service.ApproveAsync(id, request, ct);
        return Ok(ApiResponse<LotResponse>.Ok(result, "Lot approved."));
    }

    /// <summary>
    /// Reject a pending lot. Feedback is optional (trimmed, max 500 characters; longer is a
    /// 400). Only a Pending lot can be rejected — otherwise 409. The manager is emailed.
    /// </summary>
    [Authorize(Roles = "Admin")]
    [HttpPut("{id:guid}/reject")]
    [ProducesResponseType(typeof(ApiResponse<LotResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Reject(
        Guid id,
        [FromBody(EmptyBodyBehavior = Microsoft.AspNetCore.Mvc.ModelBinding.EmptyBodyBehavior.Allow)]
        RejectLotRequest? request,
        CancellationToken ct)
    {
        var result = await _service.RejectAsync(id, request ?? new RejectLotRequest(), ct);
        return Ok(ApiResponse<LotResponse>.Ok(result, "Lot rejected."));
    }

    // ═══════════════════════════════════════════════════════════════════════
    // Queries
    // ═══════════════════════════════════════════════════════════════════════

    [Authorize(Roles = "Manager,Admin")]
    [HttpGet("manager/{managerId:guid}")]
    public async Task<IActionResult> GetByManager(Guid managerId, CancellationToken ct)
    {
        if (!User.IsInRole("Admin") && GetCurrentUserId() != managerId)
            return Forbid();

        var result = await _service.GetByManagerAsync(managerId, ct);
        return Ok(ApiResponse<IEnumerable<LotResponse>>.Ok(result));
    }

    [Authorize(Roles = "Admin")]
    [HttpGet("pending")]
    public async Task<IActionResult> GetPending(CancellationToken ct)
    {
        var result = await _service.GetPendingAsync(ct);
        return Ok(ApiResponse<IEnumerable<LotResponse>>.Ok(result));
    }

    [Authorize(Roles = "Admin")]
    [HttpGet("all")]
    public async Task<IActionResult> GetAll(
        [FromQuery] int page     = 1,
        [FromQuery] int pageSize = 10,
        CancellationToken ct = default)
    {
        var result = await _service.GetAllAsync(page, pageSize, ct);
        return Ok(ApiResponse<PagedResponse<LotResponse>>.Ok(result));
    }

    [HttpGet("search")]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> Search(
        [FromServices] IValidator<SearchLotsRequest> validator,
        [FromQuery] string   city,
        [FromQuery] decimal? minPrice = null,
        [FromQuery] decimal? maxPrice = null,
        [FromQuery] int      page     = 1,
        [FromQuery] int      pageSize = 10,
        CancellationToken ct = default)
    {
        var req    = new SearchLotsRequest(city, minPrice, maxPrice, page, pageSize);
        if (Invalid(validator, req) is { } invalid)
            return invalid;

        var result = await _service.SearchByCityAsync(req, ct);

        return Ok(ApiResponse<PagedResponse<LotResponse>>.Ok(result));
    }

    /// <summary>
    /// Find nearby open parking lots with available spots.
    /// Latitude and longitude come from browser GPS — do NOT geocode driver location.
    /// Returns up to 10 results sorted by distance (nearest first).
    /// </summary>
    [HttpGet("nearby")]
    [ProducesResponseType(typeof(ApiResponse<IEnumerable<NearbyLotResponse>>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> Nearby(
        [FromServices] IValidator<NearbyLotsRequest> validator,
        [FromQuery, BindRequired] double latitude,
        [FromQuery, BindRequired] double longitude,
        [FromQuery] double   radiusKm = 2.0,
        [FromQuery] decimal? minPrice = null,
        [FromQuery] decimal? maxPrice = null,
        CancellationToken ct = default)
    {
        var req    = new NearbyLotsRequest(latitude, longitude, radiusKm, minPrice, maxPrice);
        if (Invalid(validator, req) is { } invalid)
            return invalid;

        var result = await _service.SearchNearbyAsync(req, ct);

        return Ok(ApiResponse<IEnumerable<NearbyLotResponse>>.Ok(result));
    }

    /// <summary>
    /// The 422 for a request built from query values, or null when it is valid. Automatic validation only
    /// covers bound models, so these two requests have to be checked here. Same body as Program.cs returns.
    /// </summary>
    private UnprocessableEntityObjectResult? Invalid<T>(IValidator<T> validator, T request)
    {
        var result = validator.Validate(request);
        return result.IsValid
            ? null
            : UnprocessableEntity(ApiResponse<object>.ValidationFail(new Dictionary<string, string[]>(result.ToDictionary())));
    }

    // ═══════════════════════════════════════════════════════════════════════
    // Internal service-to-service APIs
    // ═══════════════════════════════════════════════════════════════════════

    [HttpPut("/internal/lots/{id:guid}/decrement-available")]
    public async Task<IActionResult> DecrementAvailable(
        Guid id,
        [FromHeader(Name = "X-Internal-Key")] string? serviceKey,
        CancellationToken ct)
    {
        ValidateInternalKey(serviceKey);
        var available = await _service.DecrementAvailableAsync(id, ct);

        return Ok(ApiResponse<object>.Ok(new { availableSpots = available }));
    }

    [HttpPut("/internal/lots/{id:guid}/increment-available")]
    public async Task<IActionResult> IncrementAvailable(
        Guid id,
        [FromHeader(Name = "X-Internal-Key")] string? serviceKey,
        CancellationToken ct)
    {
        ValidateInternalKey(serviceKey);
        var available = await _service.IncrementAvailableAsync(id, ct);

        return Ok(ApiResponse<object>.Ok(new { availableSpots = available }));
    }

    // ── Helpers ────────────────────────────────────────────────────────────

    private Guid GetCurrentUserId()
    {
        var sub = User.FindFirstValue(ClaimTypes.NameIdentifier)
               ?? User.FindFirstValue("sub")
               ?? throw new UnauthorizedAccessException("Invalid token: user ID missing.");

        return Guid.Parse(sub);
    }

    private void ValidateInternalKey(string? providedKey)
    {
        if (!InternalKey.Matches(_config[InternalKey.ConfigKey], providedKey))
            throw new UnauthorizedAccessException("Invalid internal service key.");
    }
}
