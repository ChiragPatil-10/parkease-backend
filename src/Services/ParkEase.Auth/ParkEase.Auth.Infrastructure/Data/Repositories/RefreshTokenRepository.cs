using Microsoft.EntityFrameworkCore;
using ParkEase.Auth.Domain.Entities;
using ParkEase.Auth.Domain.Interface;

namespace ParkEase.Auth.Infrastructure.Data.Repositories;

// ── Phase 3 ───────────────────────────────────────────────────────────────

public sealed class RefreshTokenRepository : IRefreshTokenRepository
{
    private readonly AuthDbContext _db;
    public RefreshTokenRepository(AuthDbContext db) => _db = db;

    /// <summary>
    /// Looks a token up by its stored hash. The caller hashes the raw token exactly once
    /// (ITokenService.HashToken — the same call that produced the stored value); hashing
    /// again here would never match a stored token.
    /// </summary>
    public Task<RefreshToken?> GetByTokenAsync(string tokenHash, CancellationToken ct = default)
        => _db.RefreshTokens
              .Include(t => t.User)
              .FirstOrDefaultAsync(t => t.TokenHash == tokenHash, ct);

    public async Task AddAsync(RefreshToken token, CancellationToken ct = default)
    {
        await _db.RefreshTokens.AddAsync(token, ct);
        await _db.SaveChangesAsync(ct);
    }

    public async Task UpdateAsync(RefreshToken token, CancellationToken ct = default)
    {
        _db.RefreshTokens.Update(token);
        await _db.SaveChangesAsync(ct);
    }

    public async Task<int> RevokeAllActiveForUserAsync(Guid userId, CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        var active = await _db.RefreshTokens
            .Where(t => t.UserId == userId && !t.IsRevoked && t.ExpiresAt > now)
            .ToListAsync(ct);

        foreach (var token in active)
            token.Revoke();               // same entity logic as logout / refresh rotation

        if (active.Count > 0)
            await _db.SaveChangesAsync(ct);

        return active.Count;
    }
}
