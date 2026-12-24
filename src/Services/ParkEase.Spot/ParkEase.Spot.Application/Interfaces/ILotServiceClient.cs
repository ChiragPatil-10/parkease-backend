using ParkEase.Spot.Application.DTOs;

namespace ParkEase.Spot.Application.Interfaces;

public interface ILotServiceClient
{
    Task<LotDto?> GetLotAsync(Guid lotId, CancellationToken ct = default);
    Task DecrementAvailableAsync(Guid lotId, CancellationToken ct = default);
    Task IncrementAvailableAsync(Guid lotId, CancellationToken ct = default);
}
