using Microsoft.EntityFrameworkCore;
using ParkEase.Auth.Domain.Entities;
using ParkEase.Auth.Domain.Enums;
using ParkEase.Auth.Domain.Interface;

namespace ParkEase.Auth.Infrastructure.Data.Repositories;

public sealed class ManagerApplicationRepository : IManagerApplicationRepository
{
    private readonly AuthDbContext _db;
    public ManagerApplicationRepository(AuthDbContext db) => _db = db;

    public Task<ManagerApplication?> GetByIdAsync(Guid applicationId, CancellationToken ct = default)
        => _db.ManagerApplications
              .Include(a => a.User)
              .FirstOrDefaultAsync(a => a.ApplicationId == applicationId, ct);

    public Task<ManagerApplication?> GetByUserIdAsync(Guid userId, CancellationToken ct = default)
        => _db.ManagerApplications
              .FirstOrDefaultAsync(a => a.UserId == userId, ct);

    public async Task<(IEnumerable<ManagerApplication> Items, int TotalCount)> GetAllAsync(
        ApplicationStatus? statusFilter, int page, int pageSize, CancellationToken ct = default)
    {
        var query = _db.ManagerApplications.AsNoTracking();

        if (statusFilter.HasValue)
            query = query.Where(a => a.Status == statusFilter.Value);

        var total = await query.CountAsync(ct);
        var items = await query
            .OrderByDescending(a => a.CreatedAt)
            .ThenBy(a => a.ApplicationId)          // stable tie-breaker for paging
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        return (items, total);
    }

    public async Task<IReadOnlyDictionary<Guid, ApplicationStatus>> GetLatestStatusByUserIdsAsync(
        IReadOnlyCollection<Guid> userIds, CancellationToken ct = default)
    {
        if (userIds.Count == 0)
            return new Dictionary<Guid, ApplicationStatus>();

        var ids = userIds.Distinct().ToList();

        // ONE query for the whole page; only the columns needed. A user has very few
        // applications, so picking the latest per user is done in memory.
        var rows = await _db.ManagerApplications
            .AsNoTracking()
            .Where(a => ids.Contains(a.UserId))
            .Select(a => new { a.UserId, a.ApplicationId, a.Status, a.CreatedAt })
            .ToListAsync(ct);

        return rows
            .GroupBy(r => r.UserId)
            .ToDictionary(
                g => g.Key,
                g => g.OrderByDescending(r => r.CreatedAt).ThenByDescending(r => r.ApplicationId).First().Status);
    }

    public async Task AddAsync(ManagerApplication application, CancellationToken ct = default)
    {
        await _db.ManagerApplications.AddAsync(application, ct);
        await _db.SaveChangesAsync(ct);
    }

    public async Task UpdateAsync(ManagerApplication application, CancellationToken ct = default)
    {
        _db.ManagerApplications.Update(application);
        await _db.SaveChangesAsync(ct);
    }
}