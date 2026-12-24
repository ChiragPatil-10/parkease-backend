using ParkEase.Spot.Application.DTOs;

namespace ParkEase.Spot.Application.Interfaces;

public interface ILotServiceClient
{
    Task<LotDto?> GetLotAsync(Guid lotId, CancellationToken ct = default);
    /// <summary>Tells the lot its real number of spots and free spots. Does nothing when the lot no longer exists.</summary>
    Task SetSpotCountsAsync(Guid lotId, int total, int available, CancellationToken ct = default);
}
