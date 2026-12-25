using Microsoft.EntityFrameworkCore;
using Npgsql;
using ParkEase.Spot.Domain.Entities;
using ParkEase.Spot.Domain.Enums;
using ParkEase.Spot.Domain.Interfaces;
using ParkEase.Spot.Infrastructure.Data;

namespace ParkEase.Spot.Infrastructure.Data.Repositories;

public sealed class SpotRepository : ISpotRepository
{
    private readonly SpotDbContext _db;

    public SpotRepository(SpotDbContext db) => _db = db;

    public Task<ParkingSpot?> GetByIdAsync(Guid spotId, CancellationToken ct = default)
        => _db.Spots.FirstOrDefaultAsync(s => s.SpotId == spotId, ct);

    public async Task<IEnumerable<ParkingSpot>> GetByLotIdAsync(Guid lotId, CancellationToken ct = default)
        => await _db.Spots
                    .AsNoTracking()
                    .Where(s => s.LotId == lotId)
                    .OrderBy(s => s.Floor)
                    .ThenBy(s => s.SpotNumber)
                    .ToListAsync(ct);

    public async Task<IEnumerable<ParkingSpot>> GetAvailableAsync(
        Guid         lotId,
        SpotType?    spotType,
        VehicleType? vehicleType,
        bool?        isEV,
        bool?        isHandicapped,
        CancellationToken ct = default)
    {
        // Pure IQueryable chain — no in-memory filtering
        var query = _db.Spots
            .AsNoTracking()
            .Where(s => s.LotId == lotId && s.Status == SpotStatus.Available);

        if (spotType.HasValue)     query = query.Where(s => s.SpotType    == spotType.Value);
        if (vehicleType.HasValue)  query = query.Where(s => s.VehicleType == vehicleType.Value);
        if (isEV == true)          query = query.Where(s => s.IsEvCharging);
        if (isHandicapped == true) query = query.Where(s => s.IsHandicapped);

        return await query
            .OrderBy(s => s.Floor)
            .ThenBy(s => s.SpotNumber)
            .ToListAsync(ct);
    }

    public Task<int> GetAvailableCountAsync(Guid lotId, CancellationToken ct = default)
        => _db.Spots.CountAsync(s => s.LotId == lotId && s.Status == SpotStatus.Available, ct);

    public async Task<SpotCounts> GetCountsAsync(Guid lotId, CancellationToken ct = default)
        => await _db.Spots
                    .Where(s => s.LotId == lotId)
                    .GroupBy(s => s.LotId)
                    .Select(g => new SpotCounts(g.Count(), g.Count(s => s.Status == SpotStatus.Available)))
                    .FirstOrDefaultAsync(ct);   // no spots: 0 and 0

    public async Task<IReadOnlyList<Guid>> GetLotIdsAsync(CancellationToken ct = default)
        => await _db.Spots.Select(s => s.LotId).Distinct().ToListAsync(ct);

    public async Task AddAsync(ParkingSpot spot, CancellationToken ct = default)
    {
        await _db.Spots.AddAsync(spot, ct);
        await SaveNewSpotsAsync(ct);
    }

    public async Task AddRangeAsync(IEnumerable<ParkingSpot> spots, CancellationToken ct = default)
    {
        await _db.Spots.AddRangeAsync(spots, ct);
        await SaveNewSpotsAsync(ct);
    }

    /// <summary>A spot number can be used once per lot. The unique index is the judge, also for a race.</summary>
    private async Task SaveNewSpotsAsync(CancellationToken ct)
    {
        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "ix_spots_lot_id_spot_number"
        })
        {
            throw new InvalidOperationException("A spot with this number already exists in this lot.", ex); // HTTP 409
        }
    }

    public async Task UpdateAsync(ParkingSpot spot, CancellationToken ct = default)
    {
        _db.Spots.Update(spot);
        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Middleware maps this to HTTP 409
            throw;
        }
    }

    public async Task DeleteAsync(ParkingSpot spot, CancellationToken ct = default)
    {
        _db.Spots.Remove(spot);
        await _db.SaveChangesAsync(ct);
    }
}
