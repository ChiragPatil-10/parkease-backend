using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParkEase.Notification.Application.DTOs;
using ParkEase.Notification.Application.Mapping;
using ParkEase.Notification.Domain.Interfaces;

namespace ParkEase.Notification.API.Controllers;

/// <summary>
/// Optional stretch goal (spec §4) — history feed for an in-app "notifications
/// bell" later. This service is otherwise 100% event-driven, so this is the only
/// HTTP surface. The recipient's email comes straight from the JWT's "email"
/// claim (minted by Auth's TokenService), so no Auth round-trip is needed here.
/// </summary>
[ApiController]
[Route("api/v1/notifications")]
[Produces("application/json")]
[Authorize]
public sealed class NotificationController : ControllerBase
{
    private readonly INotificationRepository _repo;

    public NotificationController(INotificationRepository repo) => _repo = repo;

    [HttpGet("me")]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<NotificationHistoryResponse>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetMyHistory(
        [FromQuery] int page     = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct     = default)
    {
        var email = GetCurrentUserEmail();

        (page, pageSize) = HistoryPaging.Clamp(page, pageSize);

        var history = await _repo.GetHistoryForRecipientAsync(email, page, pageSize, ct);

        var result = history.Select(NotificationHistoryMapper.ToResponse);

        return Ok(ApiResponse<IEnumerable<NotificationHistoryResponse>>.Ok(result));
    }

    private string GetCurrentUserEmail()
        => User.FindFirstValue(JwtRegisteredClaimNames.Email)
        ?? User.FindFirstValue(ClaimTypes.Email)
        ?? throw new UnauthorizedAccessException("Invalid token: email claim missing.");
}
