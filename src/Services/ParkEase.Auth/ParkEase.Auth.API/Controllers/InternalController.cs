using Microsoft.AspNetCore.Mvc;
using ParkEase.Auth.Application.DTOs;
using ParkEase.Auth.Application.Interface;

namespace ParkEase.Auth.API.Controllers;

/// <summary>
/// Service-to-service endpoints, protected by X-Internal-Key (not JWT) — same
/// pattern as Booking's "/internal/bookings/vehicle/{id}/active-count" endpoint
/// (see BookingController.ActiveCountInternal / ValidateInternalKey). Added so
/// ParkEase.Notification's AuthServiceClient can resolve a DriverId/ManagerId
/// into an email address without a user's JWT (consumers have no request context).
/// </summary>
[ApiController]
[Produces("application/json")]
public sealed class InternalController : ControllerBase
{
    private readonly IAdminService _adminService;

    public InternalController(IAdminService adminService) => _adminService = adminService;

    [HttpGet("/internal/users/{id:guid}")]
    [ProducesResponseType(typeof(ApiResponse<InternalUserContactDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetUserContact(
        Guid id,
        [FromHeader(Name = "X-Internal-Key")] string? serviceKey,
        [FromServices] IConfiguration config,
        CancellationToken ct)
    {
        ValidateInternalKey(serviceKey, config);

        var user = await _adminService.GetUserByIdAsync(id, ct);

        return Ok(ApiResponse<InternalUserContactDto>.Ok(
            new InternalUserContactDto(user.UserId, user.Email, user.FullName)));
    }

    private static void ValidateInternalKey(string? providedKey, IConfiguration config)
    {
        var expected = config["InternalApi:ServiceKey"];

        if (string.IsNullOrWhiteSpace(expected) || providedKey != expected)
            throw new UnauthorizedAccessException("Invalid internal service key.");
    }
}

public sealed record InternalUserContactDto(Guid UserId, string Email, string FullName);
