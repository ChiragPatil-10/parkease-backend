using Microsoft.EntityFrameworkCore;
using ParkEase.Auth.Application.Interface;
using ParkEase.Auth.Application.Services;
using ParkEase.Auth.Infrastructure.Data;

namespace ParkEase.Auth.Infrastructure.Services;

/// <summary>Kept in the database, so it also holds with more than one Auth instance and after a restart.</summary>
public sealed class LoginThrottle(AuthDbContext db, ITokenService tokens, LoginProtectionSettings settings) : ILoginThrottle
{
    private TimeSpan Window => TimeSpan.FromMinutes(settings.WindowMinutes);

    public async Task<TimeSpan?> GetWaitAsync(string email, CancellationToken ct = default)
    {
        var key = tokens.HashToken(email);
        var row = await db.LoginFailures.AsNoTracking().FirstOrDefaultAsync(f => f.EmailHash == key, ct);
        if (row is null || row.Count < settings.MaxFailures)
            return null;

        var wait = row.WindowStartedAt + Window - DateTime.UtcNow;
        return wait > TimeSpan.Zero ? wait : null;
    }

    public async Task RecordFailureAsync(string email, CancellationToken ct = default)
    {
        var key    = tokens.HashToken(email);
        var now    = DateTime.UtcNow;
        var oldest = now - Window;

        // One statement, so guesses sent at the same moment are all counted.
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO login_failures AS f (email_hash, count, window_started_at) VALUES ({key}, 1, {now})
            ON CONFLICT (email_hash) DO UPDATE SET
                count             = CASE WHEN f.window_started_at <= {oldest} THEN 1 ELSE f.count + 1 END,
                window_started_at = CASE WHEN f.window_started_at <= {oldest} THEN {now} ELSE f.window_started_at END
            """, ct);

        // Rows are useless once their window is over.
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"DELETE FROM login_failures WHERE window_started_at < {now.AddDays(-1)}", ct);
    }

    public Task ClearAsync(string email, CancellationToken ct = default)
    {
        var key = tokens.HashToken(email);
        return db.LoginFailures.Where(f => f.EmailHash == key).ExecuteDeleteAsync(ct);
    }
}
