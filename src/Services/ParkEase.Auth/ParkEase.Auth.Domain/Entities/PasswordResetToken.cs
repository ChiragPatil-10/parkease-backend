namespace ParkEase.Auth.Domain.Entities;

/// <summary>
/// A one-time password reset token. Only the SHA-256 hash of the token is stored, never the
/// raw value. A token is usable until it expires or is marked used.
/// </summary>
public class PasswordResetToken
{
    public Guid      Id        { get; private set; }
    public Guid      UserId    { get; private set; }
    public string    TokenHash { get; private set; } = string.Empty;
    public DateTime  ExpiresAt { get; private set; }
    public DateTime? UsedAt    { get; private set; }
    public DateTime  CreatedAt { get; private set; }

    private PasswordResetToken() { }

    public static PasswordResetToken Create(Guid userId, string tokenHash, DateTime now, TimeSpan lifetime)
    {
        if (userId == Guid.Empty)
            throw new ArgumentException("UserId is required");

        if (string.IsNullOrWhiteSpace(tokenHash))
            throw new ArgumentException("Token hash is required");

        return new PasswordResetToken
        {
            Id        = Guid.NewGuid(),
            UserId    = userId,
            TokenHash = tokenHash,
            ExpiresAt = now + lifetime,
            UsedAt    = null,
            CreatedAt = now
        };
    }

    public bool IsUsable(DateTime now) => UsedAt is null && ExpiresAt > now;

    public void MarkUsed(DateTime now)
    {
        if (UsedAt is null)
            UsedAt = now;
    }
}
