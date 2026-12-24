using ParkEase.Auth.Domain.Entities;

namespace ParkEase.Auth.Domain.Interface;

// ── Phase 4 ───────────────────────────────────────────────────────────────

public interface IAuditLogRepository
{
    Task AddAsync(AuditLog log, CancellationToken ct = default);
}