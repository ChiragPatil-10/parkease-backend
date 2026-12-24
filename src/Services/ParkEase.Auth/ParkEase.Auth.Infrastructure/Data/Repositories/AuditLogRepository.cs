using ParkEase.Auth.Domain.Entities;
using ParkEase.Auth.Domain.Interface;

namespace ParkEase.Auth.Infrastructure.Data.Repositories;

// ── Phase 4 ───────────────────────────────────────────────────────────────

public sealed class AuditLogRepository : IAuditLogRepository
{
    private readonly AuthDbContext _db;
    public AuditLogRepository(AuthDbContext db) => _db = db;

    public async Task AddAsync(AuditLog log, CancellationToken ct = default)
    {
        await _db.AuditLogs.AddAsync(log, ct);
        await _db.SaveChangesAsync(ct);
    }
}