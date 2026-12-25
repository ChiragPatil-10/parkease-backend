using ParkEase.Auth.Domain.Entities;

namespace ParkEase.Auth.Domain.Interface;

// ── Phase 3 ───────────────────────────────────────────────────────────────

public interface IRefreshTokenRepository
{
    Task<RefreshToken?> GetByTokenAsync(string tokenHash, CancellationToken ct = default);
    Task AddAsync(RefreshToken token, CancellationToken ct = default);
    /// <summary>
    /// Stores the exchange of <paramref name="used"/> for <paramref name="next"/> in one save. False when another
    /// request exchanged the same token at the same moment; then nothing is stored.
    /// </summary>
    Task<bool> TryRotateAsync(RefreshToken used, RefreshToken next, CancellationToken ct = default);

    /// <summary>True while a token of the family can still be used, so the session is neither signed out nor revoked.</summary>
    Task<bool> FamilyIsActiveAsync(Guid familyId, CancellationToken ct = default);

    /// <summary>Ends one session: revokes every token that came from the same sign-in.</summary>
    Task RevokeFamilyAsync(Guid familyId, CancellationToken ct = default);

    /// <summary>
    /// Revokes every still-valid refresh token of the user (via RefreshToken.Revoke, the same
    /// logic logout and refresh use) and saves once. Returns how many were revoked.
    /// </summary>
    Task<int> RevokeAllActiveForUserAsync(Guid userId, CancellationToken ct = default);
}
