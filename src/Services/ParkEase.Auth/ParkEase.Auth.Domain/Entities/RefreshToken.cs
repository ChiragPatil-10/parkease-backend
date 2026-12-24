namespace ParkEase.Auth.Domain.Entities;

public class RefreshToken
{
    public Guid     TokenId   { get; private set; }
    public Guid     UserId    { get; private set; }

    // Store HASH, not raw token
    public string   TokenHash { get; private set; } = string.Empty;

    public DateTime ExpiresAt { get; private set; }
    public bool     IsRevoked { get; private set; }

    public DateTime CreatedAt { get; private set; }
    public DateTime UpdatedAt { get; private set; }

    // Navigation
    public User User { get; private set; } = null!;

    private RefreshToken() { }

    public static RefreshToken Create(Guid userId, string tokenHash, DateTime expiresAt)
    {
        if (userId == Guid.Empty)
            throw new ArgumentException("UserId is required");

        if (string.IsNullOrWhiteSpace(tokenHash))
            throw new ArgumentException("Token hash is required");

        if (expiresAt <= DateTime.UtcNow)
            throw new ArgumentException("Expiry must be in the future");

        var now = DateTime.UtcNow;

        return new RefreshToken
        {
            TokenId   = Guid.NewGuid(),
            UserId    = userId,
            TokenHash = tokenHash,
            ExpiresAt = expiresAt,
            IsRevoked = false,
            CreatedAt = now,
            UpdatedAt = now
        };
    }

    public bool IsValid() =>
        !IsRevoked && ExpiresAt > DateTime.UtcNow;

    public void Revoke()
    {
        if (IsRevoked) return;

        IsRevoked = true;
        UpdatedAt = DateTime.UtcNow;
    }
}