using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParkEase.Auth.Application.DTOs;
using ParkEase.Auth.Application.Interface;
using ParkEase.Auth.Domain.Enums;

namespace ParkEase.Auth.API.Controllers;

[ApiController]
[Produces("application/json")]
[Authorize(Roles = "Admin")]
public sealed class AdminController : ControllerBase
{
    private readonly IAdminService _adminService;

    public AdminController(IAdminService adminService)
        => _adminService = adminService;

    // ═══════════════════════════════════════════════════════════════════════
    // Existing user management — route: api/v1/auth/users (UNCHANGED)
    // ═══════════════════════════════════════════════════════════════════════

    [HttpGet("api/v1/auth/users")]
    [ProducesResponseType(typeof(ApiResponse<PagedResponse<UserSummaryDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAllUsers(
        [FromQuery] string? role,
        [FromQuery] int page     = 1,
        [FromQuery] int pageSize = 10,
        CancellationToken ct     = default)
    {
        UserRole? roleFilter = null;
        if (!string.IsNullOrWhiteSpace(role) && Enum.TryParse<UserRole>(role, true, out var parsed))
            roleFilter = parsed;

        var result = await _adminService.GetAllUsersAsync(roleFilter, page, pageSize, ct);
        return Ok(ApiResponse<PagedResponse<UserSummaryDto>>.Ok(result));
    }

    [HttpGet("api/v1/auth/users/{id:guid}")]
    [ProducesResponseType(typeof(ApiResponse<UserSummaryDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetUser(Guid id, CancellationToken ct)
    {
        var result = await _adminService.GetUserByIdAsync(id, ct);
        return Ok(ApiResponse<UserSummaryDto>.Ok(result));
    }

    [HttpPut("api/v1/auth/users/{id:guid}/suspend")]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> SuspendUser(Guid id, CancellationToken ct)
    {
        await _adminService.SuspendUserAsync(GetActorId(), id, GetIpAddress(), ct);
        return Ok(ApiResponse<object>.Ok(new { }, "User suspended."));
    }

    [HttpPut("api/v1/auth/users/{id:guid}/reactivate")]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> ReactivateUser(Guid id, CancellationToken ct)
    {
        await _adminService.ReactivateUserAsync(GetActorId(), id, GetIpAddress(), ct);
        return Ok(ApiResponse<object>.Ok(new { }, "User reactivated."));
    }

    [HttpDelete("api/v1/auth/users/{id:guid}")]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteUser(Guid id, CancellationToken ct)
    {
        await _adminService.DeleteUserAsync(GetActorId(), id, GetIpAddress(), ct);
        return Ok(ApiResponse<object>.Ok(new { }, "User deleted."));
    }

    // ═══════════════════════════════════════════════════════════════════════
    // NEW — Manager application management — route: api/v1/admin/...
    // ═══════════════════════════════════════════════════════════════════════

    /// <summary>List manager applications, optionally filtered by status.</summary>
    [HttpGet("api/v1/admin/manager-applications")]
    [ProducesResponseType(typeof(ApiResponse<PagedResponse<ManagerApplicationDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetManagerApplications(
        [FromQuery] string? status,
        [FromQuery] int page     = 1,
        [FromQuery] int pageSize = 10,
        CancellationToken ct     = default)
    {
        ApplicationStatus? statusFilter = null;
        if (!string.IsNullOrWhiteSpace(status) &&
            Enum.TryParse<ApplicationStatus>(status, true, out var parsed))
            statusFilter = parsed;

        var result = await _adminService.GetManagerApplicationsAsync(statusFilter, page, pageSize, ct);
        return Ok(ApiResponse<PagedResponse<ManagerApplicationDto>>.Ok(result));
    }

    /// <summary>Approve a manager application — activates the user.</summary>
    [HttpPut("api/v1/admin/approve-manager/{applicationId:guid}")]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ApproveManager(Guid applicationId, CancellationToken ct)
    {
        await _adminService.ApproveManagerAsync(GetActorId(), applicationId, GetIpAddress(), ct);
        return Ok(ApiResponse<object>.Ok(new { }, "Manager application approved. User is now active."));
    }

    /// <summary>Reject a manager application.</summary>
    [HttpPut("api/v1/admin/reject-manager/{applicationId:guid}")]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> RejectManager(
        Guid applicationId,
        [FromBody(EmptyBodyBehavior = Microsoft.AspNetCore.Mvc.ModelBinding.EmptyBodyBehavior.Allow)]
        RejectManagerRequest? request,
        CancellationToken ct)
    {
        await _adminService.RejectManagerAsync(GetActorId(), applicationId, request?.Feedback, GetIpAddress(), ct);
        return Ok(ApiResponse<object>.Ok(new { }, "Manager application rejected."));
    }

    // ── Helpers ───────────────────────────────────────────────────────────

    private Guid GetActorId()
    {
        var sub = User.FindFirstValue(ClaimTypes.NameIdentifier)
               ?? throw new UnauthorizedAccessException("Invalid token.");
        return Guid.Parse(sub);
    }

    private string? GetIpAddress()
        => HttpContext.Connection.RemoteIpAddress?.ToString();
}