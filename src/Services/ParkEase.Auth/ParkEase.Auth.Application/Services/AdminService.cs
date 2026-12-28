using System.Text.Json;
using ParkEase.Auth.Application.DTOs;
using ParkEase.Auth.Application.Interface;
using ParkEase.Auth.Domain.Entities;
using ParkEase.Auth.Domain.Events;
using ParkEase.Auth.Domain.Enums;
using ParkEase.Auth.Domain.Interface;

namespace ParkEase.Auth.Application.Services;

public sealed class AdminService : IAdminService
{
    private readonly IUserRepository                _users;
    private readonly IAuditLogRepository            _audit;
    private readonly IManagerApplicationRepository  _applications;
    private readonly IRefreshTokenRepository        _refreshTokens;
    private readonly IEventPublisher                _events;
    private readonly IUnitOfWork                    _unit;

    // 409 messages (InvalidOperationException -> 409 Conflict in ExceptionHandlingMiddleware).
    public const string CannotSuspendSelf        = "You can't suspend your own account.";
    public const string CannotSuspendAdmin       = "Admin accounts can't be suspended here.";
    public const string OnlyActiveCanBeSuspended = "Only active users can be suspended.";
    public const string CannotDeactivateAdmin    = "Admin accounts can't be deactivated.";
    public const string CannotDeleteSelf         = "You can't delete your own account.";
    public const string CannotDeleteAdmin        = "Admin accounts can't be deleted here.";
    public const string CannotChangeAdmin        = "Admin accounts can't be changed here.";
    public const string OnlySuspendedCanBeReactivated =
        "Only suspended users can be reactivated. Approve pending managers from Manager Applications.";

    public AdminService(
        IUserRepository               users,
        IAuditLogRepository           audit,
        IManagerApplicationRepository applications,
        IRefreshTokenRepository       refreshTokens,
        IEventPublisher               events,
        IUnitOfWork                   unit)
    {
        _users         = users;
        _audit         = audit;
        _applications  = applications;
        _refreshTokens = refreshTokens;
        _events        = events;
        _unit          = unit;
    }

    // ═══════════════════════════════════════════════════════════════════════
    // User management
    // ═══════════════════════════════════════════════════════════════════════

    public async Task<PagedResponse<UserSummaryDto>> GetAllUsersAsync(
        UserRole? roleFilter, int page, int pageSize, CancellationToken ct = default)
    {
        (page, pageSize) = Paging.Clamp(page, pageSize);

        var (items, total) = await _users.GetAllAsync(roleFilter, page, pageSize, ct);
        var users = items.ToList();

        // ONE application query for the page's inactive managers (none if there are none).
        var needApplication = users.Where(UserStatuses.NeedsApplication).Select(u => u.UserId).ToList();
        var latest = needApplication.Count == 0
            ? new Dictionary<Guid, ApplicationStatus>()
            : await _applications.GetLatestStatusByUserIdsAsync(needApplication, ct);

        return new PagedResponse<UserSummaryDto>(
            Items:      users.Select(u => MapToSummary(u, Latest(latest, u.UserId))).ToList(),
            TotalCount: total,
            Page:       page,
            PageSize:   pageSize,
            TotalPages: Paging.TotalPages(total, pageSize));
    }

    public async Task<UserSummaryDto> GetUserByIdAsync(Guid userId, CancellationToken ct = default)
    {
        var user = await _users.GetByIdAsync(userId, ct)
            ?? throw new KeyNotFoundException($"User '{userId}' not found.");
        return MapToSummary(user, await LatestApplicationAsync(user, ct));
    }

    public async Task<IReadOnlyList<UserContactDto>> GetContactsAsync(
        IReadOnlyCollection<Guid> userIds, CancellationToken ct = default)
        => (await _users.GetByIdsAsync(userIds, ct))
            .Select(u => new UserContactDto(u.UserId, u.Email, u.FullName)).ToList();

    public Task SuspendUserAsync(
        Guid actorId, Guid targetId, string? ipAddress, CancellationToken ct = default)
        => _unit.RunAsync(() => SuspendUserCoreAsync(actorId, targetId, ipAddress, ct), ct);

    private async Task SuspendUserCoreAsync(
        Guid actorId, Guid targetId, string? ipAddress, CancellationToken ct)
    {
        var user = await GetUserOrThrowAsync(targetId, ct);

        // Checked in this order; each is a 409.
        if (user.UserId == actorId)
            throw new InvalidOperationException(CannotSuspendSelf);
        if (user.Role == UserRole.Admin)
            throw new InvalidOperationException(CannotSuspendAdmin);
        if (!user.IsActive)   // status is Active exactly when IsActive
            throw new InvalidOperationException(OnlyActiveCanBeSuspended);

        var before = Snapshot(user);

        user.Deactivate();
        await _users.UpdateAsync(user, ct);

        // A suspended user must not keep refreshing. Their current access token still
        // works until it expires (Jwt:AccessTokenExpiryMinutes); refresh already checks IsActive.
        await _refreshTokens.RevokeAllActiveForUserAsync(user.UserId, ct);

        await _audit.AddAsync(AuditLog.Create(
            actorId, "SUSPEND_USER", "User", targetId,
            before, Snapshot(user), ipAddress), ct);

        await _events.PublishAsync(
            new UserSuspendedEvent(user.UserId, user.Email, user.FullName, DateTime.UtcNow), ct);
    }

    public Task ReactivateUserAsync(
        Guid actorId, Guid targetId, string? ipAddress, CancellationToken ct = default)
        => _unit.RunAsync(() => ReactivateUserCoreAsync(actorId, targetId, ipAddress, ct), ct);

    private async Task ReactivateUserCoreAsync(
        Guid actorId, Guid targetId, string? ipAddress, CancellationToken ct)
    {
        var user = await GetUserOrThrowAsync(targetId, ct);

        if (user.Role == UserRole.Admin)
            throw new InvalidOperationException(CannotChangeAdmin);

        // Pending and rejected managers must go through approve-manager, never here.
        var status = UserStatuses.For(user, await LatestApplicationAsync(user, ct));
        if (status != UserStatuses.Suspended)
            throw new InvalidOperationException(OnlySuspendedCanBeReactivated);

        var before = Snapshot(user);

        user.Activate();
        await _users.UpdateAsync(user, ct);

        await _audit.AddAsync(AuditLog.Create(
            actorId, "REACTIVATE_USER", "User", targetId,
            before, Snapshot(user), ipAddress), ct);

        await _events.PublishAsync(
            new UserReactivatedEvent(user.UserId, user.Email, user.FullName, DateTime.UtcNow), ct);
    }

    public Task DeleteUserAsync(
        Guid actorId, Guid targetId, string? ipAddress, CancellationToken ct = default)
        => _unit.RunAsync(() => DeleteUserCoreAsync(actorId, targetId, ipAddress, ct), ct);

    private async Task DeleteUserCoreAsync(
        Guid actorId, Guid targetId, string? ipAddress, CancellationToken ct)
    {
        var user = await GetUserOrThrowAsync(targetId, ct);

        // Same rule as suspend, so the platform can never be left without an admin by mistake.
        if (user.UserId == actorId)
            throw new InvalidOperationException(CannotDeleteSelf);
        if (user.Role == UserRole.Admin)
            throw new InvalidOperationException(CannotDeleteAdmin);

        var before = Snapshot(user);

        await _users.DeleteAsync(user, ct);

        await _audit.AddAsync(AuditLog.Create(
            actorId, "DELETE_USER", "User", targetId,
            before, null, ipAddress), ct);
    }

    // ═══════════════════════════════════════════════════════════════════════
    // NEW — Manager application management
    // ═══════════════════════════════════════════════════════════════════════

    public async Task<PagedResponse<ManagerApplicationDto>> GetManagerApplicationsAsync(
        ApplicationStatus? statusFilter, int page, int pageSize, CancellationToken ct = default)
    {
        (page, pageSize) = Paging.Clamp(page, pageSize);

        var (items, total) = await _applications.GetAllAsync(statusFilter, page, pageSize, ct);

        return new PagedResponse<ManagerApplicationDto>(
            Items:      items.Select(AuthService.MapToApplicationDto),
            TotalCount: total,
            Page:       page,
            PageSize:   pageSize,
            TotalPages: Paging.TotalPages(total, pageSize));
    }

    public Task ApproveManagerAsync(
        Guid actorId, Guid applicationId, string? ipAddress, CancellationToken ct = default)
        => _unit.RunAsync(() => ApproveManagerCoreAsync(actorId, applicationId, ipAddress, ct), ct);

    private async Task ApproveManagerCoreAsync(
        Guid actorId, Guid applicationId, string? ipAddress, CancellationToken ct)
    {
        var application = await GetApplicationOrThrowAsync(applicationId, ct);
        var user        = await GetUserOrThrowAsync(application.UserId, ct);

        var beforeApp  = SnapshotApplication(application);
        var beforeUser = Snapshot(user);

        // Both changes are made before the first save. The repositories share one DbContext, so that save
        // commits the application and the activated user together: never one without the other.
        application.Approve();
        user.Activate();
        await _applications.UpdateAsync(application, ct);
        await _users.UpdateAsync(user, ct);

        await _audit.AddAsync(AuditLog.Create(
            actorId, "APPROVE_MANAGER", "ManagerApplication", applicationId,
            beforeApp, SnapshotApplication(application), ipAddress), ct);

        await _audit.AddAsync(AuditLog.Create(
            actorId, "ACTIVATE_USER", "User", user.UserId,
            beforeUser, Snapshot(user), ipAddress), ct);

        await _events.PublishAsync(
            new ManagerApplicationApprovedEvent(
                user.UserId, user.Email, user.FullName, application.BusinessName, DateTime.UtcNow), ct);
    }

    public Task RejectManagerAsync(
        Guid actorId, Guid applicationId, string? feedback, string? ipAddress, CancellationToken ct = default)
        => _unit.RunAsync(() => RejectManagerCoreAsync(actorId, applicationId, feedback, ipAddress, ct), ct);

    private async Task RejectManagerCoreAsync(
        Guid actorId, Guid applicationId, string? feedback, string? ipAddress, CancellationToken ct)
    {
        // Trim / empty -> null / max 500 (ArgumentException -> 400) before touching the DB.
        var normalizedFeedback = ManagerApplication.NormalizeFeedback(feedback);

        var application = await GetApplicationOrThrowAsync(applicationId, ct);
        var before      = SnapshotApplication(application);

        application.Reject(normalizedFeedback);
        await _applications.UpdateAsync(application, ct);

        await _audit.AddAsync(AuditLog.Create(
            actorId, "REJECT_MANAGER", "ManagerApplication", applicationId,
            before, SnapshotApplication(application), ipAddress), ct);

        await _events.PublishAsync(
            new ManagerApplicationRejectedEvent(
                application.UserId, application.Email, application.FullName,
                application.BusinessName, DateTime.UtcNow, application.Feedback), ct);
    }

    // ═══════════════════════════════════════════════════════════════════════
    // Private helpers
    // ═══════════════════════════════════════════════════════════════════════

    private async Task<User> GetUserOrThrowAsync(Guid id, CancellationToken ct)
        => await _users.GetByIdAsync(id, ct)
           ?? throw new KeyNotFoundException($"User '{id}' not found.");

    private async Task<ManagerApplication> GetApplicationOrThrowAsync(Guid id, CancellationToken ct)
        => await _applications.GetByIdAsync(id, ct)
           ?? throw new KeyNotFoundException($"Manager application '{id}' not found.");

    /// <summary>The latest application status, looked up only when the status depends on it.</summary>
    private async Task<ApplicationStatus?> LatestApplicationAsync(User user, CancellationToken ct)
    {
        if (!UserStatuses.NeedsApplication(user))
            return null;

        var latest = await _applications.GetLatestStatusByUserIdsAsync(new[] { user.UserId }, ct);
        return Latest(latest, user.UserId);
    }

    private static ApplicationStatus? Latest(IReadOnlyDictionary<Guid, ApplicationStatus> latest, Guid userId)
        => latest.TryGetValue(userId, out var s) ? s : null;

    private static UserSummaryDto MapToSummary(User u, ApplicationStatus? latestApplication)
        => new(u.UserId, u.FullName, u.Email, u.Role.ToString(), u.IsActive, u.CreatedAt,
               UserStatuses.For(u, latestApplication));

    private static string Snapshot(User u)
        => JsonSerializer.Serialize(new { u.UserId, u.Email, u.Role, u.IsActive });

    private static string SnapshotApplication(ManagerApplication a)
        => JsonSerializer.Serialize(new { a.ApplicationId, a.UserId, a.Email, a.Status, a.Feedback });
}