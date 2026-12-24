using ParkEase.Spot.Domain.Entities;

namespace ParkEase.Spot.Domain.Interfaces;

public interface IAuditLogRepository
{
    Task AddAsync(SpotAuditLog log, CancellationToken ct = default);
}
