using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParkEase.Auth.Application.DTOs;
using ParkEase.Auth.Application.Interface;

namespace ParkEase.Auth.API.Controllers;

[ApiController]
[Route("api/v1/auth")]
[Produces("application/json")]
public sealed class AuthController : ControllerBase
{
    public const string ForgotPasswordMessage =
        "If an account exists for this email, a reset link has been sent.";

    private readonly IAuthService          _authService;
    private readonly IPasswordResetService _passwordReset;

    public AuthController(IAuthService authService, IPasswordResetService passwordReset)
    {
        _authService   = authService;
        _passwordReset = passwordReset;
    }

    // ═══════════════════════════════════════════════════════════════════════
    // PHASE 1 — Register, Login, Health
    // ═══════════════════════════════════════════════════════════════════════

    /// <summary>Register a new driver with email and password.</summary>
    /// <response code="201">Registration successful, JWT returned.</response>
    /// <response code="409">Email is already registered.</response>
    /// <response code="422">Validation errors.</response>
    [HttpPost("register/driver")]
    [ProducesResponseType(typeof(ApiResponse<AuthResponse>), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> RegisterDriver(
        [FromBody] RegisterDriverRequest request,
        CancellationToken ct)
    {
        var result = await _authService.RegisterDriverAsync(request, ct);
        return CreatedAtAction(nameof(GetProfile), ApiResponse<AuthResponse>.Ok(result, "Registration successful."));
    }

    /// <summary>Submit a manager application — account pending admin approval.</summary>
    /// <response code="201">Application submitted successfully.</response>
    /// <response code="409">Email is already registered.</response>
    /// <response code="422">Validation errors.</response>
    [HttpPost("register/manager")]
    [ProducesResponseType(typeof(ApiResponse<ManagerApplicationDto>), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> RegisterManager(
        [FromBody] RegisterManagerRequest request,
        CancellationToken ct)
    {
        var result = await _authService.RegisterManagerAsync(request, ct);
        return StatusCode(StatusCodes.Status201Created,
            ApiResponse<ManagerApplicationDto>.Ok(result, "Application submitted. Awaiting admin approval."));
    }

    /// <summary>Login with email and password.</summary>
    /// <response code="200">Login successful, JWT returned.</response>
    /// <response code="401">Invalid credentials or suspended account.</response>
    [HttpPost("login")]
    [ProducesResponseType(typeof(ApiResponse<AuthResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Login(
        [FromBody] LoginRequest request,
        CancellationToken ct)
    {
        var result = await _authService.LoginAsync(request, ct);
        return Ok(ApiResponse<AuthResponse>.Ok(result, "Login successful."));
    }

    /// <summary>Ask for a password reset link. Always the same response.</summary>
    /// <response code="200">Always, whether or not the email has an account that can reset.</response>
    /// <response code="422">The email is missing or not a valid email format.</response>
    [AllowAnonymous]
    [HttpPost("forgot-password")]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> ForgotPassword(
        [FromBody] ForgotPasswordRequest request,
        CancellationToken ct)
    {
        await _passwordReset.ForgotPasswordAsync(request.Email, ct);
        return Ok(ApiResponse<object>.Ok(new { }, ForgotPasswordMessage));
    }

    /// <summary>Set a new password with the token from the reset email.</summary>
    /// <response code="200">Password reset.</response>
    /// <response code="400">The token is invalid, expired or already used.</response>
    /// <response code="422">The new password does not meet the rules.</response>
    [AllowAnonymous]
    [HttpPost("reset-password")]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> ResetPassword(
        [FromBody] ResetPasswordRequest request,
        CancellationToken ct)
    {
        await _passwordReset.ResetPasswordAsync(request.Token, request.NewPassword, ct);
        return Ok(ApiResponse<object>.Ok(new { }, "Password reset successfully."));
    }

    /// <summary>Simple liveness probe used by Docker / K8s.</summary>
    [HttpGet("/api/v1/health")]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status200OK)]
    public IActionResult Health()
        => Ok(ApiResponse<object>.Ok(new
        {
            status    = "healthy",
            service   = "ParkEase.Auth",
            timestamp = DateTime.UtcNow
        }));

    // ═══════════════════════════════════════════════════════════════════════
    // PHASE 2 — Profile management (requires valid JWT)
    // ═══════════════════════════════════════════════════════════════════════

    /// <summary>Get own profile.</summary>
    [Authorize]
    [HttpGet("profile")]
    [ProducesResponseType(typeof(ApiResponse<UserDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetProfile(CancellationToken ct)
    {
        var userId = GetCurrentUserId();
        var result = await _authService.GetProfileAsync(userId, ct);
        return Ok(ApiResponse<UserDto>.Ok(result));
    }

    /// <summary>Update own profile (name, phone, profile picture).</summary>
    [Authorize]
    [HttpPut("profile")]
    [ProducesResponseType(typeof(ApiResponse<UserDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> UpdateProfile(
        [FromBody] UpdateProfileRequest request,
        CancellationToken ct)
    {
        var userId = GetCurrentUserId();
        var result = await _authService.UpdateProfileAsync(userId, request, ct);
        return Ok(ApiResponse<UserDto>.Ok(result, "Profile updated successfully."));
    }

    /// <summary>Change password — old password must be verified first.</summary>
    [Authorize]
    [HttpPut("password")]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> ChangePassword(
        [FromBody] ChangePasswordRequest request,
        CancellationToken ct)
    {
        var userId = GetCurrentUserId();
        await _authService.ChangePasswordAsync(userId, request, ct);
        return Ok(ApiResponse<object>.Ok(new { }, "Password changed successfully."));
    }

    /// <summary>Deactivate own account.</summary>
    [Authorize]
    [HttpDelete("deactivate")]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Deactivate(CancellationToken ct)
    {
        var userId = GetCurrentUserId();
        await _authService.DeactivateAsync(userId, ct);
        return Ok(ApiResponse<object>.Ok(new { }, "Account deactivated."));
    }

    // ═══════════════════════════════════════════════════════════════════════
    // PHASE 3 — Refresh token & Logout
    // ═══════════════════════════════════════════════════════════════════════

    /// <summary>Issue a new JWT using a valid refresh token.</summary>
    [HttpPost("refresh")]
    [ProducesResponseType(typeof(ApiResponse<AuthResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Refresh(
        [FromBody] RefreshTokenRequest request,
        CancellationToken ct)
    {
        var result = await _authService.RefreshTokenAsync(request.RefreshToken, ct);
        return Ok(ApiResponse<AuthResponse>.Ok(result, "Token refreshed."));
    }

    /// <summary>Logout — invalidates the supplied refresh token.</summary>
    [HttpPost("logout")]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Logout(
        [FromBody] LogoutRequest request,
        CancellationToken ct)
    {
        await _authService.LogoutAsync(request.RefreshToken, ct);
        return Ok(ApiResponse<object>.Ok(new { }, "Logged out successfully."));
    }

    // ═══════════════════════════════════════════════════════════════════════
    // PHASE 5 — Google OAuth
    // ═══════════════════════════════════════════════════════════════════════

    /// <summary>Login or register via Google OAuth2.</summary>
    [HttpPost("oauth/google")]
    [ProducesResponseType(typeof(ApiResponse<AuthResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> GoogleOAuth(
        [FromBody] OAuthCallbackRequest request,
        CancellationToken ct)
    {
        var result = await _authService.GoogleOAuthAsync(request.Code, ct);
        return Ok(ApiResponse<AuthResponse>.Ok(result, "OAuth login successful."));
    }

    // ── Helper ────────────────────────────────────────────────────────────

    private Guid GetCurrentUserId()
    {
        var sub = User.FindFirstValue(ClaimTypes.NameIdentifier)
               ?? User.FindFirstValue(JwtRegisteredClaimNames.Sub)
               ?? throw new UnauthorizedAccessException("Invalid token: user ID missing.");
        return Guid.Parse(sub);
    }

    private static class JwtRegisteredClaimNames
    {
        public const string Sub = "sub";
    }
}