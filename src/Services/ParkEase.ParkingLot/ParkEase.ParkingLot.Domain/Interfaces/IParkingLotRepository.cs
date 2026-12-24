using ParkEase.ParkingLot.Domain.Entities;

namespace ParkEase.ParkingLot.Domain.Interfaces;

public interface IParkingLotRepository
{
    Task<ParkingLotEntity?>               GetByIdAsync(Guid lotId, CancellationToken ct = default);
    Task<IEnumerable<ParkingLotEntity>>   GetByManagerAsync(Guid managerId, CancellationToken ct = default);
    Task<IEnumerable<ParkingLotEntity>>   GetPendingAsync(CancellationToken ct = default);
    Task<(IEnumerable<ParkingLotEntity> Items, int TotalCount)> GetAllAsync(
        int page, int pageSize, CancellationToken ct = default);
    Task<(IEnumerable<ParkingLotEntity> Items, int TotalCount)> SearchByCityAsync(
        string city, decimal? minPrice, decimal? maxPrice,
        int page, int pageSize, CancellationToken ct = default);
    Task<IEnumerable<ParkingLotEntity>>   GetByBoundingBoxAsync(
        double minLat, double maxLat, double minLng, double maxLng,
        decimal? minPrice, decimal? maxPrice,
        CancellationToken ct = default);
    Task AddAsync(ParkingLotEntity lot, CancellationToken ct = default);
    Task UpdateAsync(ParkingLotEntity lot, CancellationToken ct = default);
    /// <summary>
    /// Loads the lot, applies <paramref name="change"/> and saves. When someone else saved the lot in between,
    /// it reloads and applies the change again to the new values, so neither write is lost.
    /// <paramref name="change"/> can therefore run more than once and must not have side effects.
    /// Returns null when the lot does not exist.
    /// </summary>
    Task<ParkingLotEntity?> ModifyAsync(Guid lotId, Action<ParkingLotEntity> change, CancellationToken ct = default);
    Task DeleteAsync(ParkingLotEntity lot, CancellationToken ct = default);
}