using Microsoft.EntityFrameworkCore;
using ParkEase.Auth.Domain.Entities;
using ParkEase.Auth.Domain.Interface;
using ParkEase.Auth.Domain.Enums;

namespace ParkEase.Auth.Infrastructure.Data.Repositories;

public sealed class UserRepository : IUserRepository
{
    private readonly AuthDbContext _db;

    public UserRepository(AuthDbContext db) => _db = db;

    public Task<User?> GetByEmailAsync(string email, CancellationToken ct = default)
        => _db.Users
              .FirstOrDefaultAsync(u => u.Email == email.Trim().ToLowerInvariant(), ct);

    public Task<User?> GetByIdAsync(Guid userId, CancellationToken ct = default)
        => _db.Users
              .FirstOrDefaultAsync(u => u.UserId == userId, ct);

    public Task<bool> EmailExistsAsync(string email, CancellationToken ct = default)
        => _db.Users
              .AnyAsync(u => u.Email == email.Trim().ToLowerInvariant(), ct);

    public async Task AddAsync(User user, CancellationToken ct = default)
    {
        await _db.Users.AddAsync(user, ct);
        await _db.SaveChangesAsync(ct);
    }

    // ── Phase 2 ───────────────────────────────────────────────────────────

    public async Task UpdateAsync(User user, CancellationToken ct = default)
    {
        _db.Users.Update(user);
        await _db.SaveChangesAsync(ct);
    }

    // ── Phase 4 ───────────────────────────────────────────────────────────

    public async Task<(IEnumerable<User> Items, int TotalCount)> GetAllAsync(
        UserRole? roleFilter, int page, int pageSize, CancellationToken ct = default)
    {
        var query = _db.Users.AsQueryable();

        if (roleFilter.HasValue)
            query = query.Where(u => u.Role == roleFilter.Value);

        var total = await query.CountAsync(ct);
        var items = await query
            .OrderByDescending(u => u.CreatedAt)
            .ThenBy(u => u.UserId)                 // stable tie-breaker for paging
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        return (items, total);
    }

    public async Task DeleteAsync(User user, CancellationToken ct = default)
    {
        _db.Users.Remove(user);
        await _db.SaveChangesAsync(ct);
    }

    // ── Phase 5 ───────────────────────────────────────────────────────────

    public Task<User?> GetByOAuthAsync(string provider, string oauthId, CancellationToken ct = default)
        => _db.Users.FirstOrDefaultAsync(
            u => u.OAuthProvider == provider && u.OAuthId == oauthId, ct);
}