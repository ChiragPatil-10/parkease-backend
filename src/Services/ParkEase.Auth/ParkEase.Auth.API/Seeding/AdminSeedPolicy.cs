namespace ParkEase.Auth.API.Seeding;

public sealed record AdminSeedCredentials(string Email, string Password);

/// <summary>
/// Decides how the first Admin account is seeded. The initial email and password come
/// from configuration (AdminSeed:Email / AdminSeed:Password — user-secrets locally, the
/// AdminSeed__Email / AdminSeed__Password environment variables elsewhere); there is no
/// built-in default password.
///
///   Development : no password configured -> seeding is skipped (returns null).
///   Elsewhere   : no password, no email, a known default password or a short password
///                 -> throws, so the service refuses to start without a safe admin account.
/// </summary>
public static class AdminSeedPolicy
{
    public const string DevelopmentDefaultEmail = "admin@parkease.com";
    public const int    MinPasswordLength       = 10;

    // The password this project used to ship with — never accepted outside Development.
    private const string KnownDefaultPassword = "Admin@123";

    public static AdminSeedCredentials? Resolve(IConfiguration config, bool isDevelopment)
    {
        var email    = config["AdminSeed:Email"];
        var password = config["AdminSeed:Password"];

        if (string.IsNullOrWhiteSpace(password))
        {
            if (isDevelopment)
                return null;

            throw new InvalidOperationException(
                "No Admin user exists and AdminSeed:Password is not configured. " +
                "Set the AdminSeed__Email and AdminSeed__Password environment variables " +
                "(or user-secrets AdminSeed:Email / AdminSeed:Password in Development).");
        }

        if (string.IsNullOrWhiteSpace(email))
        {
            if (!isDevelopment)
                throw new InvalidOperationException(
                    "AdminSeed:Email is not configured. Set the AdminSeed__Email environment variable.");

            email = DevelopmentDefaultEmail;
        }

        if (!isDevelopment)
        {
            if (password == KnownDefaultPassword)
                throw new InvalidOperationException(
                    "AdminSeed:Password is the well-known default password. Choose a different one.");

            if (password.Length < MinPasswordLength)
                throw new InvalidOperationException(
                    $"AdminSeed:Password must be at least {MinPasswordLength} characters outside Development.");
        }

        return new AdminSeedCredentials(email.Trim(), password);
    }
}
