using ParkEase.Auth.Domain.Entities;
using ParkEase.Auth.Domain.Enums;

namespace ParkEase.Auth.Domain.Interface;

public interface IManagerApplicationRepository
{
    Task<ManagerApplication?> GetByIdAsync(Guid applicationId, CancellationToken ct = default);
    Task<ManagerApplication?> GetByUserIdAsync(Guid userId, CancellationToken ct = default);
    Task<(IEnumerable<ManagerApplication> Items, int TotalCount)> GetAllAsync(
        ApplicationStatus? statusFilter, int page, int pageSize, CancellationToken ct = default);

    /// <summary>
    /// The status of each user's LATEST application (newest CreatedAt, ties broken by id),
    /// for many users in ONE query. Users with no application are absent from the result.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, ApplicationStatus>> GetLatestStatusByUserIdsAsync(
        IReadOnlyCollection<Guid> userIds, CancellationToken ct = default);

    Task AddAsync(ManagerApplication application, CancellationToken ct = default);
    Task UpdateAsync(ManagerApplication application, CancellationToken ct = default);
}
