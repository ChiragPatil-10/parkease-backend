using ParkEase.Auth.Application.DTOs;

namespace ParkEase.Auth.Application.Interface;

public interface IAuthService
{
    // ── Phase 1 (unchanged) ───────────────────────────────────────────────
    Task<AuthResponse> LoginAsync(LoginRequest request, CancellationToken ct = default);

    // ── Phase 2 (unchanged) ───────────────────────────────────────────────
    Task<UserDto>  GetProfileAsync(Guid userId, CancellationToken ct = default);
    Task<UserDto>  UpdateProfileAsync(Guid userId, UpdateProfileRequest request, CancellationToken ct = default);
    Task           ChangePasswordAsync(Guid userId, ChangePasswordRequest request, CancellationToken ct = default);
    Task           DeactivateAsync(Guid userId, CancellationToken ct = default);

    // ── Phase 3 (unchanged) ───────────────────────────────────────────────
    Task<AuthResponse> RefreshTokenAsync(string refreshToken, CancellationToken ct = default);
    Task               LogoutAsync(string refreshToken, CancellationToken ct = default);

    // ── Phase 5 (unchanged) ───────────────────────────────────────────────
    Task<AuthResponse> GoogleOAuthAsync(string code, CancellationToken ct = default);

    // ── New: Split signup flows ───────────────────────────────────────────
    Task<AuthResponse>         RegisterDriverAsync(RegisterDriverRequest request, CancellationToken ct = default);
    Task<ManagerApplicationDto> RegisterManagerAsync(RegisterManagerRequest request, CancellationToken ct = default);
}