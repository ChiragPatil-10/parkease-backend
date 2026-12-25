using ParkEase.ParkingLot.Application.DTOs;

namespace ParkEase.ParkingLot.Application.Interfaces;

public interface IParkingLotService
{
    // CRUD
    Task<LotResponse> CreateAsync(Guid managerId, CreateLotRequest req, CancellationToken ct = default);
    Task<LotResponse> GetByIdAsync(Guid lotId, CancellationToken ct = default);
    /// <summary>
    /// For the public page: a lot that is not approved is visible only to its manager and to admins, and the admin's
    /// feedback too. GetByIdAsync is for the other services.
    /// </summary>
    Task<LotResponse> GetForVisitorAsync(Guid lotId, Guid? visitorId, bool isAdmin, CancellationToken ct = default);
    Task<LotResponse> UpdateAsync(Guid lotId, Guid requesterId, UpdateLotRequest req, CancellationToken ct = default);
    Task DeleteAsync(Guid lotId, Guid requesterId, bool isAdmin, CancellationToken ct = default);

    // Status
    Task<LotResponse> ToggleOpenAsync(Guid lotId, Guid managerId, CancellationToken ct = default);
    Task<LotResponse> ApproveAsync(Guid lotId, ApproveLotRequest req, CancellationToken ct = default);
    Task<LotResponse> RejectAsync(Guid lotId, RejectLotRequest req, CancellationToken ct = default);

    // Queries
    Task<IEnumerable<LotResponse>> GetByManagerAsync(Guid managerId, CancellationToken ct = default);
    Task<IEnumerable<LotResponse>> GetPendingAsync(CancellationToken ct = default);
    Task<PagedResponse<LotResponse>> GetAllAsync(int page, int pageSize, CancellationToken ct = default);
    Task<PagedResponse<LotResponse>> SearchByCityAsync(SearchLotsRequest req, CancellationToken ct = default);
    Task<IEnumerable<NearbyLotResponse>> SearchNearbyAsync(NearbyLotsRequest req, CancellationToken ct = default);

    // Availability
    Task<int> DecrementAvailableAsync(Guid lotId, CancellationToken ct = default);
    Task<int> IncrementAvailableAsync(Guid lotId, CancellationToken ct = default);
    /// <summary>Stores the counts the Spot service reports. Sending the same counts again changes nothing.</summary>
    Task<int> SetSpotCountsAsync(Guid lotId, int total, int available, CancellationToken ct = default);
}
