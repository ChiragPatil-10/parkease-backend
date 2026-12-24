using Microsoft.EntityFrameworkCore;
using ParkEase.Auth.Domain.Entities;
using ParkEase.Auth.Domain.Interface;

namespace ParkEase.Auth.Infrastructure.Data.Repositories;

public sealed class PasswordResetTokenRepository : IPasswordResetTokenRepository
{
    private readonly AuthDbContext _db;
    public PasswordResetTokenRepository(AuthDbContext db) => _db = db;

    public async Task AddAsync(PasswordResetToken token, CancellationToken ct = default)
    {
        await _db.PasswordResetTokens.AddAsync(token, ct);
        await _db.SaveChangesAsync(ct);
    }

    public Task<PasswordResetToken?> GetByHashAsync(string tokenHash, CancellationToken ct = default)
        => _db.PasswordResetTokens.FirstOrDefaultAsync(t => t.TokenHash == tokenHash, ct);

    public async Task UpdateAsync(PasswordResetToken token, CancellationToken ct = default)
    {
        _db.PasswordResetTokens.Update(token);
        await _db.SaveChangesAsync(ct);
    }

    public Task<int> CountCreatedSinceAsync(Guid userId, DateTime since, CancellationToken ct = default)
        => _db.PasswordResetTokens.CountAsync(t => t.UserId == userId && t.CreatedAt >= since, ct);

    public async Task InvalidateUnusedAsync(Guid userId, DateTime now, CancellationToken ct = default)
    {
        var unused = await _db.PasswordResetTokens
            .Where(t => t.UserId == userId && t.UsedAt == null)
            .ToListAsync(ct);

        foreach (var token in unused)
            token.MarkUsed(now);

        if (unused.Count > 0)
            await _db.SaveChangesAsync(ct);
    }

    public async Task<int> DeleteExpiredAsync(DateTime expiredBefore, CancellationToken ct = default)
    {
        var expired = await _db.PasswordResetTokens
            .Where(t => t.ExpiresAt < expiredBefore)
            .ToListAsync(ct);

        if (expired.Count == 0)
            return 0;

        _db.PasswordResetTokens.RemoveRange(expired);
        await _db.SaveChangesAsync(ct);
        return expired.Count;
    }
}
