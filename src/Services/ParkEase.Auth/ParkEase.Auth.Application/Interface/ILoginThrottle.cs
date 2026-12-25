namespace ParkEase.Auth.Application.Interface;

/// <summary>
/// Limits password guessing against one account, whatever addresses the guesses come from (the Gateway only
/// limits each address). It counts per email and behaves the same for emails without an account.
/// </summary>
public interface ILoginThrottle
{
    /// <summary>How long this email must wait, or null when it may try now.</summary>
    Task<TimeSpan?> GetWaitAsync(string email, CancellationToken ct = default);
    Task RecordFailureAsync(string email, CancellationToken ct = default);
    Task ClearAsync(string email, CancellationToken ct = default);
}
