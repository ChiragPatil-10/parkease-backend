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
    Task DeleteAsync(ParkingLotEntity lot, CancellationToken ct = default);
}