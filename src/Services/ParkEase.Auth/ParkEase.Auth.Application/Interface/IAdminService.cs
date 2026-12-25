using ParkEase.Auth.Application.DTOs;
using ParkEase.Auth.Domain.Enums;

namespace ParkEase.Auth.Application.Interface;

public interface IAdminService
{
    // ── Existing user management (unchanged) ──────────────────────────────
    Task<PagedResponse<UserSummaryDto>> GetAllUsersAsync(
        UserRole? roleFilter, int page, int pageSize, CancellationToken ct = default);
    Task<UserSummaryDto> GetUserByIdAsync(Guid userId, CancellationToken ct = default);
    /// <summary>For the other services. Users that do not exist are left out.</summary>
    Task<IReadOnlyList<UserContactDto>> GetContactsAsync(IReadOnlyCollection<Guid> userIds, CancellationToken ct = default);
    Task SuspendUserAsync(Guid actorId, Guid targetId, string? ipAddress, CancellationToken ct = default);
    Task ReactivateUserAsync(Guid actorId, Guid targetId, string? ipAddress, CancellationToken ct = default);
    Task DeleteUserAsync(Guid actorId, Guid targetId, string? ipAddress, CancellationToken ct = default);

    // ── New: Manager application management ───────────────────────────────
    Task<PagedResponse<ManagerApplicationDto>> GetManagerApplicationsAsync(
        ApplicationStatus? statusFilter, int page, int pageSize, CancellationToken ct = default);
    Task ApproveManagerAsync(Guid actorId, Guid applicationId, string? ipAddress, CancellationToken ct = default);
    Task RejectManagerAsync(Guid actorId, Guid applicationId, string? feedback, string? ipAddress, CancellationToken ct = default);
}