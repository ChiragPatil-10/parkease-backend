using Microsoft.Extensions.Logging;
using ParkEase.Auth.Application.DTOs;
using ParkEase.Auth.Application.Interface;
using ParkEase.Auth.Domain.Entities;
using ParkEase.Auth.Domain.Events;
using ParkEase.Auth.Domain.Enums;
using ParkEase.Auth.Domain.Interface;

namespace ParkEase.Auth.Application.Services;

public sealed class AuthService : IAuthService
{
    /// <summary>
    /// Two tabs, or a retry after a lost answer, may send the same refresh token twice. Within this time that is
    /// normal; later it means the token was copied.
    /// </summary>
    public static readonly TimeSpan ReuseGrace = TimeSpan.FromSeconds(30);

    private readonly IUserRepository               _users;
    private readonly IRefreshTokenRepository       _tokens;
    private readonly IManagerApplicationRepository _applications;
    private readonly IPasswordHasher               _hasher;
    private readonly ITokenService                 _tokenService;
    private readonly IGoogleOAuthService           _google;
    private readonly IEventPublisher               _events;
    private readonly IUnitOfWork                   _unit;
    private readonly ILoginThrottle                _throttle;
    private readonly ILogger<AuthService>          _logger;

    public AuthService(
        IUserRepository               users,
        IRefreshTokenRepository       tokens,
        IManagerApplicationRepository applications,
        IPasswordHasher               hasher,
        ITokenService                 tokenService,
        IGoogleOAuthService           google,
        IEventPublisher               events,
        IUnitOfWork                   unit,
        ILoginThrottle                throttle,
        ILogger<AuthService>          logger)
    {
        _users        = users;
        _tokens       = tokens;
        _applications = applications;
        _hasher       = hasher;
        _tokenService = tokenService;
        _google       = google;
        _events       = events;
        _unit         = unit;
        _throttle     = throttle;
        _logger       = logger;
    }

    // ── Phase 1 ───────────────────────────────────────────────────────────

    public async Task<AuthResponse> LoginAsync(LoginRequest req, CancellationToken ct = default)
    {
        const string invalid = "Invalid email or password.";
        var email = req.Email.Trim().ToLowerInvariant();

        if (await _throttle.GetWaitAsync(email, ct) is { } wait)
        {
            LoginFailed("Throttled", null);
            throw new TooManyLoginAttemptsException(wait);
        }

        var user = await _users.GetByEmailAsync(email, ct);

        // An unknown email, an account that only has Google sign-in and a wrong password all get the same answer,
        // after the same work: nobody can find out here which emails have an account.
        bool correct;
        if (user?.PasswordHash is null)
        {
            _hasher.VerifyNothing(req.Password);
            correct = false;
        }
        else
        {
            correct = _hasher.Verify(req.Password, user.PasswordHash);
        }

        if (!correct || user is null)
        {
            await _throttle.RecordFailureAsync(email, ct);
            LoginFailed(user is null ? "UnknownEmail" : "WrongPassword", user?.UserId);
            throw new UnauthorizedAccessException(invalid);
        }

        await _throttle.ClearAsync(email, ct);

        // From here on the caller knows the password, so the state of the account may be told.
        if (!user.IsActive)
            LoginFailed("Inactive", user.UserId);

        if (user.Role == UserRole.Manager && !user.IsActive)
        {
            var latest = await _applications.GetLatestStatusByUserIdsAsync(new[] { user.UserId }, ct);
            ApplicationStatus? status = latest.TryGetValue(user.UserId, out var s) ? s : null;

            // Same decision as UserStatuses.For: pending, rejected, anything else is a suspension.
            throw new UnauthorizedAccessException(UserStatuses.For(user, status) switch
            {
                UserStatuses.PendingApproval => "Your manager account is pending admin approval.",
                UserStatuses.Rejected        => "Your manager application was not approved. Check your email for details.",
                _                            => "Account is suspended. Contact support."
            });
        }

        if (!user.IsActive)
            throw new UnauthorizedAccessException("Account is suspended. Contact support.");

        return await BuildAuthResponseAsync(user, ct);
    }

    // ── Split signup flows ────────────────────────────────────────────────

    public Task<AuthResponse> RegisterDriverAsync(
        RegisterDriverRequest req, CancellationToken ct = default)
        => _unit.RunAsync(() => RegisterDriverCoreAsync(req, ct), ct);

    private async Task<AuthResponse> RegisterDriverCoreAsync(RegisterDriverRequest req, CancellationToken ct)
    {
        var email = req.Email.Trim().ToLowerInvariant();

        if (await _users.EmailExistsAsync(email, ct))
            throw new InvalidOperationException($"Email '{email}' is already registered.");

        var user = User.Create(
            fullName:     req.FullName,
            email:        email,
            passwordHash: _hasher.Hash(req.Password),
            role:         UserRole.Driver,
            phone:        req.Phone);

        await _users.AddAsync(user, ct);

        await _events.PublishAsync(
            new UserRegisteredEvent(user.UserId, user.Email, user.FullName, user.Role.ToString(), DateTime.UtcNow), ct);

        return await BuildAuthResponseAsync(user, ct);
    }

    /// <summary>The user, the application and the event are stored together: never a user without an application.</summary>
    public Task<ManagerApplicationDto> RegisterManagerAsync(
        RegisterManagerRequest req, CancellationToken ct = default)
        => _unit.RunAsync(() => RegisterManagerCoreAsync(req, ct), ct);

    private async Task<ManagerApplicationDto> RegisterManagerCoreAsync(RegisterManagerRequest req, CancellationToken ct)
    {
        var email = req.Email.Trim().ToLowerInvariant();

        if (await _users.EmailExistsAsync(email, ct))
            throw new InvalidOperationException($"Email '{email}' is already registered.");

        // IsActive = false — user cannot login until admin approves
        var user = User.CreatePendingManager(
            fullName:     req.FullName,
            email:        email,
            passwordHash: _hasher.Hash(req.Password),
            phone:        req.Phone);

        await _users.AddAsync(user, ct);

        await _events.PublishAsync(
            new UserRegisteredEvent(user.UserId, user.Email, user.FullName, user.Role.ToString(), DateTime.UtcNow), ct);

        var application = ManagerApplication.Create(
            userId:         user.UserId,
            fullName:       req.FullName,
            email:          email,
            phone:          req.Phone,
            businessName:   req.BusinessName,
            parkingAddress: req.ParkingAddress);

        await _applications.AddAsync(application, ct);
        return MapToApplicationDto(application);
    }

    // ── Phase 2 ───────────────────────────────────────────────────────────

    public async Task<UserDto> GetProfileAsync(Guid userId, CancellationToken ct = default)
        => MapToUserDto(await GetUserOrThrowAsync(userId, ct));

    public async Task<UserDto> UpdateProfileAsync(
        Guid userId, UpdateProfileRequest req, CancellationToken ct = default)
    {
        var user = await GetUserOrThrowAsync(userId, ct);
        user.UpdateProfile(req.FullName, req.Phone, req.ProfilePicUrl);
        await _users.UpdateAsync(user, ct);
        return MapToUserDto(user);
    }

    public Task ChangePasswordAsync(
        Guid userId, ChangePasswordRequest req, CancellationToken ct = default)
        => _unit.RunAsync(() => ChangePasswordCoreAsync(userId, req, ct), ct);

    private async Task ChangePasswordCoreAsync(Guid userId, ChangePasswordRequest req, CancellationToken ct)
    {
        var user = await GetUserOrThrowAsync(userId, ct);

        if (user.PasswordHash is null)
            throw new InvalidOperationException("OAuth users cannot change password.");

        if (!_hasher.Verify(req.OldPassword, user.PasswordHash))
            throw new UnauthorizedAccessException("Old password is incorrect.");

        user.ChangePassword(_hasher.Hash(req.NewPassword));
        await _users.UpdateAsync(user, ct);

        // Every device must sign in again with the new password. Access tokens already
        // issued stay valid until they expire (token versioning is a separate, deferred item).
        await _tokens.RevokeAllActiveForUserAsync(user.UserId, ct);

        await _events.PublishAsync(
            new PasswordChangedEvent(user.UserId, user.Email, user.FullName, DateTime.UtcNow), ct);
    }

    public Task DeactivateAsync(Guid userId, CancellationToken ct = default)
        => _unit.RunAsync(() => DeactivateCoreAsync(userId, ct), ct);

    private async Task DeactivateCoreAsync(Guid userId, CancellationToken ct)
    {
        var user = await GetUserOrThrowAsync(userId, ct);

        // Nobody can reactivate an admin, so the last one would lock everyone out (409).
        if (user.Role == UserRole.Admin)
            throw new InvalidOperationException(AdminService.CannotDeactivateAdmin);

        user.Deactivate();
        await _users.UpdateAsync(user, ct);

        // As with a suspension, the account must not keep refreshing. An access token already issued
        // stays valid until it expires.
        await _tokens.RevokeAllActiveForUserAsync(user.UserId, ct);
    }

    // ── Phase 3 ───────────────────────────────────────────────────────────

    public async Task<AuthResponse> RefreshTokenAsync(string rawToken, CancellationToken ct = default)
    {
        var stored = await _tokens.GetByTokenAsync(_tokenService.HashToken(rawToken), ct)
            ?? throw new UnauthorizedAccessException("Invalid refresh token.");

        if (!stored.IsValid() && !await IsRepeatedExchangeAsync(stored, ct))
            throw new UnauthorizedAccessException("Refresh token has expired or been revoked.");

        var user = await GetUserOrThrowAsync(stored.UserId, ct);

        // Second line of defence, for a token that was not revoked when the account became inactive.
        if (!user.IsActive)
            throw new UnauthorizedAccessException("Account is suspended. Contact support.");

        var (response, next) = CreateSession(user, stored.FamilyId);

        // False: another tab exchanged the same token at this very moment. Both keep working.
        if (stored.IsRevoked || !await _tokens.TryRotateAsync(stored, next, ct))
            await _tokens.AddAsync(next, ct);

        return response;
    }

    /// <summary>
    /// A token that was already exchanged comes back. Right after the exchange that is harmless. Later, someone
    /// else has a copy: the whole session is ended, for the owner and for the thief.
    /// </summary>
    private async Task<bool> IsRepeatedExchangeAsync(RefreshToken stored, CancellationToken ct)
    {
        if (stored.RotatedAt is not { } rotatedAt || stored.ExpiresAt <= DateTime.UtcNow)
            return false;

        if (!await _tokens.FamilyIsActiveAsync(stored.FamilyId, ct))
            return false; // signed out, or already ended

        if (DateTime.UtcNow - rotatedAt <= ReuseGrace)
            return true;

        AuthMetrics.RefreshTokensReused.Add(1);
        _logger.LogWarning(
            "[SECURITY] A used refresh token of user {UserId} came back; session {FamilyId} is ended.",
            stored.UserId, stored.FamilyId);
        await _tokens.RevokeFamilyAsync(stored.FamilyId, ct);
        return false;
    }

    public async Task LogoutAsync(string rawToken, CancellationToken ct = default)
    {
        var stored = await _tokens.GetByTokenAsync(_tokenService.HashToken(rawToken), ct);
        if (stored is not null)
            await _tokens.RevokeFamilyAsync(stored.FamilyId, ct);
    }

    // ── Phase 5 ───────────────────────────────────────────────────────────

    public async Task<AuthResponse> GoogleOAuthAsync(string code, CancellationToken ct = default)
    {
        var (email, oauthId, fullName) = await _google.GetUserInfoAsync(code, ct);

        var user = await _users.GetByOAuthAsync("google", oauthId, ct)
                ?? await _users.GetByEmailAsync(email, ct);

        if (user is null)
        {
            user = User.CreateOAuth(fullName, email, "google", oauthId);
            await _users.AddAsync(user, ct);
        }

        if (!user.IsActive)
            throw new UnauthorizedAccessException("Account is suspended. Contact support.");

        return await BuildAuthResponseAsync(user, ct);
    }

    // ── Internal helper (used by AdminService) ────────────────────────────

    internal static ManagerApplicationDto MapToApplicationDto(ManagerApplication a)
        => new(a.ApplicationId, a.UserId, a.FullName, a.Email, a.Phone,
               a.BusinessName, a.ParkingAddress, a.Status.ToString(), a.CreatedAt, a.Feedback);

    // ── Private helpers ───────────────────────────────────────────────────

    private async Task<User> GetUserOrThrowAsync(Guid userId, CancellationToken ct)
        => await _users.GetByIdAsync(userId, ct)
           ?? throw new KeyNotFoundException($"User '{userId}' not found.");

    private async Task<AuthResponse> BuildAuthResponseAsync(User user, CancellationToken ct)
    {
        var (response, refreshToken) = CreateSession(user, familyId: null);
        await _tokens.AddAsync(refreshToken, ct);
        return response;
    }

    /// <summary>New tokens for the user; the caller stores the refresh token.</summary>
    private (AuthResponse Response, RefreshToken Token) CreateSession(User user, Guid? familyId)
    {
        var (accessToken, expiresAt) = _tokenService.GenerateAccessToken(user);
        var rawRefresh    = _tokenService.GenerateRefreshToken();
        var refreshExpiry = DateTime.UtcNow.AddDays(_tokenService.RefreshTokenExpiryDays);

        return (
            new AuthResponse(accessToken, rawRefresh, expiresAt, MapToUserDto(user)),
            RefreshToken.Create(user.UserId, _tokenService.HashToken(rawRefresh), refreshExpiry, familyId));
    }

    private void LoginFailed(string reason, Guid? userId)
    {
        AuthMetrics.LoginsFailed.Add(1, new KeyValuePair<string, object?>("reason", reason));
        _logger.LogWarning("[SECURITY] Sign-in failed: {Reason} (user {UserId})", reason, userId);
    }

    private static UserDto MapToUserDto(User user)
        => new(user.UserId, user.FullName, user.Email, user.Role.ToString(), user.ProfilePicUrl, user.Phone);
}