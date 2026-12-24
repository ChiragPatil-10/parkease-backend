namespace ParkEase.Booking.Application.Sagas;

/// <summary>
/// How the saga retries a guarded spot release that failed (Spot slow, restarting, or a timed-out Reserve
/// that is still committing). One retry per entry in <see cref="Delays"/>, so the default is 3 attempts in
/// total: now, after 1 s, after 2 s. A release that is still failing after that is logged at Error and
/// does not fault the saga. Tests register an instance with zero delays.
/// </summary>
public sealed class SpotReleaseRetryPolicy
{
    public IReadOnlyList<TimeSpan> Delays { get; init; } = new[] { TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2) };

    public int MaxAttempts => Delays.Count + 1;
}
