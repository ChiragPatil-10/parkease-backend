using ParkEase.Auth.Domain.Enums;

namespace ParkEase.Auth.Domain.Entities;

public class User
{
    // ── Columns ──────────────────────────────────────────────────────────

    public Guid UserId { get; private set; }

    public string FullName { get; private set; } = string.Empty;

    public string Email { get; private set; } = string.Empty;

    // Nullable → supports OAuth users (Phase 5)
    public string? PasswordHash { get; private set; }

    public string? Phone { get; private set; }

    public UserRole Role { get; private set; } = UserRole.Driver;

    public bool IsActive { get; private set; } = true;

    public string? ProfilePicUrl { get; private set; }  // Phase 2

    // OAuth fields (Phase 5)
    public string? OAuthProvider { get; private set; }
    public string? OAuthId { get; private set; }

    public DateTime CreatedAt { get; private set; }

    public DateTime UpdatedAt { get; private set; }

    // ── Navigation ────────────────────────────────────────────────────────

    public ICollection<RefreshToken> RefreshTokens { get; private set; } = new List<RefreshToken>();

    // ── EF Core ───────────────────────────────────────────────────────────

    private User() { }

    // ── Driver Registration (immediate access) ────────────────────────────

    public static User Create(
        string fullName,
        string email,
        string passwordHash,
        UserRole role,
        string? phone = null)
    {
        if (string.IsNullOrWhiteSpace(fullName))
            throw new ArgumentException("Full name is required");

        if (string.IsNullOrWhiteSpace(email))
            throw new ArgumentException("Email is required");

        if (string.IsNullOrWhiteSpace(passwordHash))
            throw new ArgumentException("Password is required");

        var now = DateTime.UtcNow;

        return new User
        {
            UserId       = Guid.NewGuid(),
            FullName     = fullName.Trim(),
            Email        = email.Trim().ToLowerInvariant(),
            PasswordHash = passwordHash,
            Role         = role,
            Phone        = phone,
            IsActive     = true,    // Drivers are immediately active
            CreatedAt    = now,
            UpdatedAt    = now
        };
    }

    // ── Manager Registration (pending approval — IsActive = false) ────────

    public static User CreatePendingManager(
        string fullName,
        string email,
        string passwordHash,
        string? phone = null)
    {
        if (string.IsNullOrWhiteSpace(fullName))
            throw new ArgumentException("Full name is required");

        if (string.IsNullOrWhiteSpace(email))
            throw new ArgumentException("Email is required");

        if (string.IsNullOrWhiteSpace(passwordHash))
            throw new ArgumentException("Password is required");

        var now = DateTime.UtcNow;

        return new User
        {
            UserId       = Guid.NewGuid(),
            FullName     = fullName.Trim(),
            Email        = email.Trim().ToLowerInvariant(),
            PasswordHash = passwordHash,
            Role         = UserRole.Manager,
            Phone        = phone,
            IsActive     = false,   // Cannot login until Admin approves
            CreatedAt    = now,
            UpdatedAt    = now
        };
    }

    // ── Phase 5: OAuth Registration ───────────────────────────────────────

    public static User CreateOAuth(
        string fullName,
        string email,
        string provider,
        string oauthId)
    {
        if (string.IsNullOrWhiteSpace(fullName))
            throw new ArgumentException("Full name is required");

        if (string.IsNullOrWhiteSpace(email))
            throw new ArgumentException("Email is required");

        if (string.IsNullOrWhiteSpace(provider))
            throw new ArgumentException("OAuth provider is required");

        if (string.IsNullOrWhiteSpace(oauthId))
            throw new ArgumentException("OAuth id is required");

        var now = DateTime.UtcNow;

        return new User
        {
            UserId        = Guid.NewGuid(),
            FullName      = fullName.Trim(),
            Email         = email.Trim().ToLowerInvariant(),
            PasswordHash  = null,
            Role          = UserRole.Driver,
            OAuthProvider = provider,
            OAuthId       = oauthId,
            IsActive      = true,
            CreatedAt     = now,
            UpdatedAt     = now
        };
    }

    // ── Behaviours ────────────────────────────────────────────────────────

    public void Deactivate()
    {
        if (!IsActive) return;
        IsActive  = false;
        UpdatedAt = DateTime.UtcNow;
    }

    public void Activate()
    {
        if (IsActive) return;
        IsActive  = true;
        UpdatedAt = DateTime.UtcNow;
    }

    public void UpdateProfile(string fullName, string? phone, string? profilePicUrl)
    {
        if (string.IsNullOrWhiteSpace(fullName))
            throw new ArgumentException("Full name is required.");

        FullName = fullName.Trim();

        // null keeps the stored value; an empty or blank string clears it on purpose.
        if (phone is not null)
            Phone = string.IsNullOrWhiteSpace(phone) ? null : phone.Trim();

        if (profilePicUrl is not null)
            ProfilePicUrl = string.IsNullOrWhiteSpace(profilePicUrl) ? null : profilePicUrl.Trim();

        UpdatedAt = DateTime.UtcNow;
    }

    public void ChangePassword(string newPasswordHash)
    {
        if (string.IsNullOrWhiteSpace(newPasswordHash))
            throw new ArgumentException("Password hash cannot be empty.");

        if (OAuthProvider is not null)
            throw new InvalidOperationException("OAuth users cannot change password directly.");

        PasswordHash = newPasswordHash;
        UpdatedAt    = DateTime.UtcNow;
    }
}