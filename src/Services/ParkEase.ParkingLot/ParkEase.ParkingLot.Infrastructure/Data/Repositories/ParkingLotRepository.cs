using Microsoft.EntityFrameworkCore;
using ParkEase.ParkingLot.Domain.Entities;
using ParkEase.ParkingLot.Domain.Enums;
using ParkEase.ParkingLot.Domain.Interfaces;

namespace ParkEase.ParkingLot.Infrastructure.Data.Repositories;

public sealed class ParkingLotRepository : IParkingLotRepository
{
    private readonly ParkingLotDbContext _db;

    public ParkingLotRepository(ParkingLotDbContext db) => _db = db;

    public Task<ParkingLotEntity?> GetByIdAsync(Guid lotId, CancellationToken ct = default)
        => _db.ParkingLots.FirstOrDefaultAsync(p => p.LotId == lotId, ct);

    public async Task<IEnumerable<ParkingLotEntity>> GetByManagerAsync(
        Guid managerId, CancellationToken ct = default)
        => await _db.ParkingLots
                    .Where(p => p.ManagerId == managerId)
                    .OrderByDescending(p => p.CreatedAt)
                    .ToListAsync(ct);

    public async Task<IEnumerable<ParkingLotEntity>> GetPendingAsync(
        CancellationToken ct = default)
        => await _db.ParkingLots
                    .Where(p => p.ApprovalStatus == ApprovalStatus.Pending)
                    .OrderBy(p => p.CreatedAt)
                    .ToListAsync(ct);

    public async Task<(IEnumerable<ParkingLotEntity> Items, int TotalCount)> GetAllAsync(
        int page, int pageSize, CancellationToken ct = default)
    {
        var query = _db.ParkingLots.AsQueryable();
        var total = await query.CountAsync(ct);
        var items = await query
            .OrderByDescending(p => p.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        return (items, total);
    }

    public async Task<(IEnumerable<ParkingLotEntity> Items, int TotalCount)> SearchByCityAsync(
        string city, decimal? minPrice, decimal? maxPrice,
        int page, int pageSize, CancellationToken ct = default)
    {
        var query = _db.ParkingLots
            .Where(p => p.IsApproved && p.City == city);

        if (minPrice.HasValue)
            query = query.Where(p => p.MaxPricePerHour >= minPrice.Value);

        if (maxPrice.HasValue)
            query = query.Where(p => p.MinPricePerHour <= maxPrice.Value);

        var total = await query.CountAsync(ct);
        var items = await query
            .OrderBy(p => p.AvailableSpots == 0)    // lots with free spots first
            .ThenBy(p => p.MinPricePerHour)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        return (items, total);
    }

    /// <summary>
    /// Fetches approved lots within a lat/lng bounding box.
    /// IsOpen and AvailableSpots filtering happens in the service layer after
    /// Haversine distance is calculated — keeping the DB query simple and fast.
    /// </summary>
    public async Task<IEnumerable<ParkingLotEntity>> GetByBoundingBoxAsync(
        double minLat, double maxLat, double minLng, double maxLng,
        decimal? minPrice, decimal? maxPrice,
        CancellationToken ct = default)
    {
        // Only approved lots are ever shown to drivers
        var query = _db.ParkingLots
            .Where(p => p.IsApproved
                     && p.Latitude  >= minLat && p.Latitude  <= maxLat
                     && p.Longitude >= minLng && p.Longitude <= maxLng);

        if (minPrice.HasValue)
            query = query.Where(p => p.MaxPricePerHour >= minPrice.Value);

        if (maxPrice.HasValue)
            query = query.Where(p => p.MinPricePerHour <= maxPrice.Value);

        return await query.ToListAsync(ct);
    }

    public async Task AddAsync(ParkingLotEntity lot, CancellationToken ct = default)
    {
        await _db.ParkingLots.AddAsync(lot, ct);
        await _db.SaveChangesAsync(ct);
    }

    public async Task UpdateAsync(ParkingLotEntity lot, CancellationToken ct = default)
    {
        _db.ParkingLots.Update(lot);
        await _db.SaveChangesAsync(ct);
    }

    private const int MaxModifyAttempts = 5;

    public async Task<ParkingLotEntity?> ModifyAsync(
        Guid lotId, Action<ParkingLotEntity> change, CancellationToken ct = default)
    {
        for (var attempt = 1; ; attempt++)
        {
            var lot = await GetByIdAsync(lotId, ct);
            if (lot is null)
                return null;

            change(lot);

            try
            {
                await _db.SaveChangesAsync(ct);
                return lot;
            }
            catch (DbUpdateConcurrencyException) when (attempt < MaxModifyAttempts)
            {
                // Discards our change and takes the values now in the database (or detaches a deleted lot).
                await _db.Entry(lot).ReloadAsync(ct);
            }
        }
    }

    public async Task DeleteAsync(ParkingLotEntity lot, CancellationToken ct = default)
    {
        _db.ParkingLots.Remove(lot);
        await _db.SaveChangesAsync(ct);
    }
}
