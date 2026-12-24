using ParkEase.Auth.Domain.Entities;

namespace ParkEase.Auth.Domain.Interface;

public interface IPasswordResetTokenRepository
{
    Task AddAsync(PasswordResetToken token, CancellationToken ct = default);

    /// <summary>Looks a token up by the hash of the raw token.</summary>
    Task<PasswordResetToken?> GetByHashAsync(string tokenHash, CancellationToken ct = default);

    Task UpdateAsync(PasswordResetToken token, CancellationToken ct = default);

    /// <summary>How many tokens were created for the user at or after <paramref name="since"/>.</summary>
    Task<int> CountCreatedSinceAsync(Guid userId, DateTime since, CancellationToken ct = default);

    /// <summary>Marks every still-unused token of the user as used (a new request replaces older ones).</summary>
    Task InvalidateUnusedAsync(Guid userId, DateTime now, CancellationToken ct = default);

    /// <summary>Deletes tokens that expired before <paramref name="expiredBefore"/>. Returns how many.</summary>
    Task<int> DeleteExpiredAsync(DateTime expiredBefore, CancellationToken ct = default);
}
