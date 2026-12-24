using ParkEase.Auth.Application.DTOs;
using ParkEase.Auth.Application.Interface;
using ParkEase.Auth.Domain.Entities;
using ParkEase.Auth.Domain.Events;
using ParkEase.Auth.Domain.Enums;
using ParkEase.Auth.Domain.Interface;

namespace ParkEase.Auth.Application.Services;

public sealed class AuthService : IAuthService
{
    private readonly IUserRepository               _users;
    private readonly IRefreshTokenRepository       _tokens;
    private readonly IManagerApplicationRepository _applications;
    private readonly IPasswordHasher               _hasher;
    private readonly ITokenService                 _tokenService;
    private readonly IGoogleOAuthService           _google;
    private readonly IEventPublisher               _events;

    public AuthService(
        IUserRepository               users,
        IRefreshTokenRepository       tokens,
        IManagerApplicationRepository applications,
        IPasswordHasher               hasher,
        ITokenService                 tokenService,
        IGoogleOAuthService           google,
        IEventPublisher               events)
    {
        _users        = users;
        _tokens       = tokens;
        _applications = applications;
        _hasher       = hasher;
        _tokenService = tokenService;
        _google       = google;
        _events       = events;
    }

    // ── Phase 1 ───────────────────────────────────────────────────────────

    public async Task<AuthResponse> LoginAsync(LoginRequest req, CancellationToken ct = default)
    {
        const string invalid = "Invalid email or password.";
        var email = req.Email.Trim().ToLowerInvariant();

        var user = await _users.GetByEmailAsync(email, ct)
            ?? throw new UnauthorizedAccessException(invalid);

        // The password comes first: an account's state is only ever told to someone who knows the password.
        if (user.PasswordHash is null)
            throw new UnauthorizedAccessException("Please use your OAuth provider to sign in.");

        if (!_hasher.Verify(req.Password, user.PasswordHash))
            throw new UnauthorizedAccessException(invalid);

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

    public async Task<AuthResponse> RegisterDriverAsync(
        RegisterDriverRequest req, CancellationToken ct = default)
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

    public async Task<ManagerApplicationDto> RegisterManagerAsync(
        RegisterManagerRequest req, CancellationToken ct = default)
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

    public async Task ChangePasswordAsync(
        Guid userId, ChangePasswordRequest req, CancellationToken ct = default)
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

    public async Task DeactivateAsync(Guid userId, CancellationToken ct = default)
    {
        var user = await GetUserOrThrowAsync(userId, ct);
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

        if (!stored.IsValid())
            throw new UnauthorizedAccessException("Refresh token has expired or been revoked.");

        var user = await GetUserOrThrowAsync(stored.UserId, ct);

        // Second line of defence, for a token that was not revoked when the account became inactive.
        if (!user.IsActive)
            throw new UnauthorizedAccessException("Account is suspended. Contact support.");

        stored.Revoke();
        await _tokens.UpdateAsync(stored, ct);
        return await BuildAuthResponseAsync(user, ct);
    }

    public async Task LogoutAsync(string rawToken, CancellationToken ct = default)
    {
        var stored = await _tokens.GetByTokenAsync(_tokenService.HashToken(rawToken), ct);
        if (stored is not null)
        {
            stored.Revoke();
            await _tokens.UpdateAsync(stored, ct);
        }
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
        var (accessToken, expiresAt) = _tokenService.GenerateAccessToken(user);
        var rawRefresh    = _tokenService.GenerateRefreshToken();
        var refreshExpiry = DateTime.UtcNow.AddDays(_tokenService.RefreshTokenExpiryDays);

        var refreshToken = RefreshToken.Create(
            user.UserId, _tokenService.HashToken(rawRefresh), refreshExpiry);
        await _tokens.AddAsync(refreshToken, ct);

        return new AuthResponse(accessToken, rawRefresh, expiresAt, MapToUserDto(user));
    }

    private static UserDto MapToUserDto(User user)
        => new(user.UserId, user.FullName, user.Email, user.Role.ToString(), user.ProfilePicUrl, user.Phone);
}