using ParkEase.Spot.Domain.Entities;
using ParkEase.Spot.Domain.Interfaces;
using ParkEase.Spot.Infrastructure.Data;

namespace ParkEase.Spot.Infrastructure.Data.Repositories;

public sealed class AuditLogRepository : IAuditLogRepository
{
    private readonly SpotDbContext _db;

    public AuditLogRepository(SpotDbContext db) => _db = db;

    public async Task AddAsync(SpotAuditLog log, CancellationToken ct = default)
    {
        await _db.AuditLogs.AddAsync(log, ct);
        await _db.SaveChangesAsync(ct);
    }
}
