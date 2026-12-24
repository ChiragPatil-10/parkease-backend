using ParkEase.Auth.Domain.Entities;

namespace ParkEase.Auth.Domain.Interface;

// ── Phase 3 ───────────────────────────────────────────────────────────────

public interface IRefreshTokenRepository
{
    Task<RefreshToken?> GetByTokenAsync(string tokenHash, CancellationToken ct = default);
    Task AddAsync(RefreshToken token, CancellationToken ct = default);
    Task UpdateAsync(RefreshToken token, CancellationToken ct = default);

    /// <summary>
    /// Revokes every still-valid refresh token of the user (via RefreshToken.Revoke, the same
    /// logic logout and refresh use) and saves once. Returns how many were revoked.
    /// </summary>
    Task<int> RevokeAllActiveForUserAsync(Guid userId, CancellationToken ct = default);
}
