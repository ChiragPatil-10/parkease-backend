using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParkEase.Vehicle.Application.DTOs;
using ParkEase.Vehicle.Application.Interfaces;

namespace ParkEase.Vehicle.API.Controllers;

[ApiController]
[Route("api/vehicles")]
[Produces("application/json")]
public sealed class VehicleController : ControllerBase
{
    private readonly IVehicleService _service;

    public VehicleController(IVehicleService service)
    {
        _service = service;
    }

    // ═══════════════════════════════════════════════════════════════════════════
    // CRUD — Driver-facing
    // ═══════════════════════════════════════════════════════════════════════════

    [Authorize(Roles = "Driver")]
    [HttpPost]
    [ProducesResponseType(typeof(ApiResponse<VehicleResponse>), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> Create(
        [FromBody] CreateVehicleRequest request,
        CancellationToken ct)
    {
        var result = await _service.CreateAsync(GetCurrentUserId(), request, ct);

        return StatusCode(StatusCodes.Status201Created,
            ApiResponse<VehicleResponse>.Ok(result, "Vehicle registered successfully."));
    }

    [Authorize(Roles = "Driver")]
    [HttpGet("my")]
    [ProducesResponseType(typeof(ApiResponse<IEnumerable<VehicleResponse>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetMy(CancellationToken ct)
    {
        var result = await _service.GetByDriverAsync(GetCurrentUserId(), ct);
        return Ok(ApiResponse<IEnumerable<VehicleResponse>>.Ok(result));
    }

    [Authorize(Roles = "Driver")]
    [HttpGet("{id:guid}")]
    [ProducesResponseType(typeof(ApiResponse<VehicleResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetById(Guid id, CancellationToken ct)
    {
        var result = await _service.GetByIdAsync(id, GetCurrentUserId(), isInternal: false, ct);
        return Ok(ApiResponse<VehicleResponse>.Ok(result));
    }

    /// <summary>
    /// Confirm-before-delete flow:
    /// 1. Call without ?confirm=true — if the vehicle has active bookings, returns 409
    ///    with a message the frontend surfaces as a confirmation prompt.
    /// 2. Call again with ?confirm=true to proceed with deletion regardless.
    /// </summary>
    [Authorize(Roles = "Driver")]
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete(
        Guid id,
        [FromQuery] bool confirm = false,
        CancellationToken ct = default)
    {
        await _service.DeleteAsync(id, GetCurrentUserId(), confirm, ct);
        return Ok(ApiResponse<object>.Ok(new { }, "Vehicle deleted."));
    }

    // ═══════════════════════════════════════════════════════════════════════════
    // Internal — called by Booking Service
    // ═══════════════════════════════════════════════════════════════════════════

    [HttpGet("/internal/vehicles/{id:guid}/validate")]
    [ProducesResponseType(typeof(ApiResponse<VehicleValidationResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> ValidateInternal(
        Guid id,
        [FromHeader(Name = "X-Internal-Key")] string? serviceKey,
        [FromServices] IConfiguration config,
        CancellationToken ct)
    {
        ValidateInternalKey(serviceKey, config);
        var result = await _service.ValidateAsync(id, ct);
        return Ok(ApiResponse<VehicleValidationResponse>.Ok(result));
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
        var expected = config["InternalApi:ServiceKey"];

        if (string.IsNullOrWhiteSpace(expected) || providedKey != expected)
            throw new UnauthorizedAccessException("Invalid internal service key.");
    }
}
