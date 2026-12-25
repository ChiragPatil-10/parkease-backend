using System.Security.Cryptography;
using ParkEase.Auth.Application.Interface;
using ParkEase.Auth.Domain.Entities;
using ParkEase.Auth.Domain.Events;
using ParkEase.Auth.Domain.Interface;

namespace ParkEase.Auth.Application.Services;

public sealed class PasswordResetService : IPasswordResetService
{
    private static readonly TimeSpan RateWindow   = TimeSpan.FromHours(1);
    private static readonly TimeSpan CleanupAfter = TimeSpan.FromHours(24);

    private readonly IUserRepository               _users;
    private readonly IPasswordResetTokenRepository _resetTokens;
    private readonly IRefreshTokenRepository       _refreshTokens;
    private readonly IPasswordHasher               _hasher;
    private readonly ITokenService                 _tokenService;
    private readonly IEventPublisher               _events;
    private readonly PasswordResetSettings         _settings;
    private readonly IUnitOfWork                   _unit;
    private readonly ILoginThrottle                _throttle;

    public PasswordResetService(
        IUserRepository               users,
        IPasswordResetTokenRepository resetTokens,
        IRefreshTokenRepository       refreshTokens,
        IPasswordHasher               hasher,
        ITokenService                 tokenService,
        IEventPublisher               events,
        PasswordResetSettings         settings,
        IUnitOfWork                   unit,
        ILoginThrottle                throttle)
    {
        _users         = users;
        _resetTokens   = resetTokens;
        _refreshTokens = refreshTokens;
        _hasher        = hasher;
        _tokenService  = tokenService;
        _events        = events;
        _settings      = settings;
        _unit          = unit;
        _throttle      = throttle;
    }

    /// <summary>32 bytes from the cryptographic RNG, base64url encoded (no padding).</summary>
    public static string GenerateRawToken()
        => Base64UrlEncode(RandomNumberGenerator.GetBytes(32));

    public Task ForgotPasswordAsync(string email, CancellationToken ct = default)
        => _unit.RunAsync(() => ForgotPasswordCoreAsync(email, ct), ct);

    private async Task ForgotPasswordCoreAsync(string email, CancellationToken ct)
    {
        var normalized = email.Trim().ToLowerInvariant();
        var user = await _users.GetByEmailAsync(normalized, ct);

        // Suspended, rejected and pending managers and unknown emails get nothing. OAuth-only
        // accounts have no password to reset. The caller sees the same response in all cases.
        if (user is null || !user.IsActive || user.OAuthProvider is not null || user.PasswordHash is null)
            return;

        var now = DateTime.UtcNow;

        if (await _resetTokens.CountCreatedSinceAsync(user.UserId, now - RateWindow, ct) >= _settings.MaxPerHour)
            return;

        // Opportunistic cleanup: rows are kept for 24 hours after expiry, then removed.
        await _resetTokens.DeleteExpiredAsync(now - CleanupAfter, ct);

        // A new request replaces older links.
        await _resetTokens.InvalidateUnusedAsync(user.UserId, now, ct);

        var raw     = GenerateRawToken();
        var expires = TimeSpan.FromMinutes(_settings.ExpiryMinutes);
        var token   = PasswordResetToken.Create(user.UserId, _tokenService.HashToken(raw), now, expires);
        await _resetTokens.AddAsync(token, ct);

        await _events.PublishAsync(
            new PasswordResetRequestedEvent(
                user.UserId, user.Email, user.FullName, raw, token.ExpiresAt, now), ct);
    }

    public Task ResetPasswordAsync(string rawToken, string newPassword, CancellationToken ct = default)
        => _unit.RunAsync(() => ResetPasswordCoreAsync(rawToken, newPassword, ct), ct);

    private async Task ResetPasswordCoreAsync(string rawToken, string newPassword, CancellationToken ct)
    {
        var now   = DateTime.UtcNow;
        var token = await _resetTokens.GetByHashAsync(_tokenService.HashToken(rawToken), ct);

        if (token is null || !token.IsUsable(now))
            throw new InvalidPasswordResetTokenException();

        var user = await _users.GetByIdAsync(token.UserId, ct);
        if (user is null || !user.IsActive || user.OAuthProvider is not null || user.PasswordHash is null)
            throw new InvalidPasswordResetTokenException();

        // Mark the token used BEFORE changing the password so a replay can never succeed twice.
        token.MarkUsed(now);
        await _resetTokens.UpdateAsync(token, ct);

        user.ChangePassword(_hasher.Hash(newPassword));
        await _users.UpdateAsync(user, ct);

        await _refreshTokens.RevokeAllActiveForUserAsync(user.UserId, ct);
        await _throttle.ClearAsync(user.Email, ct); // the owner is back

        await _events.PublishAsync(
            new PasswordChangedEvent(user.UserId, user.Email, user.FullName, now), ct);
    }

    private static string Base64UrlEncode(byte[] bytes)
        => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
