using ParkEase.Auth.Domain.Entities;
using ParkEase.Auth.Domain.Enums;

namespace ParkEase.Auth.Domain.Interface;

public interface IUserRepository
{
    // ── Phase 1 ───────────────────────────────────────────────────────────
    Task<User?> GetByEmailAsync(string email, CancellationToken ct = default);
    Task<User?> GetByIdAsync(Guid userId, CancellationToken ct = default);
    Task<IReadOnlyList<User>> GetByIdsAsync(IReadOnlyCollection<Guid> userIds, CancellationToken ct = default);
    Task<bool>  EmailExistsAsync(string email, CancellationToken ct = default);
    Task        AddAsync(User user, CancellationToken ct = default);

    // ── Phase 2 ───────────────────────────────────────────────────────────
    Task UpdateAsync(User user, CancellationToken ct = default);

    // ── Phase 4 ───────────────────────────────────────────────────────────
    Task<(IEnumerable<User> Items, int TotalCount)> GetAllAsync(
        UserRole? roleFilter, int page, int pageSize, CancellationToken ct = default);
    Task DeleteAsync(User user, CancellationToken ct = default);

    // ── Phase 5 ───────────────────────────────────────────────────────────
    Task<User?> GetByOAuthAsync(string provider, string oauthId, CancellationToken ct = default);
}