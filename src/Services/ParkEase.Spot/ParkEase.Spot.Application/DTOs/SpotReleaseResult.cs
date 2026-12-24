namespace ParkEase.Spot.Application.DTOs;

/// <summary>What a Release call did.</summary>
public enum SpotReleaseOutcome
{
    /// <summary>The spot was Reserved or Occupied and is now Available; the lot count was incremented once.</summary>
    Released,

    /// <summary>The spot was already Available. Nothing changed, the lot count was not touched (idempotent success).</summary>
    AlreadyAvailable,

    /// <summary>Another booking holds the spot. Nothing changed, the lot count was not touched.</summary>
    NotHeld
}

public sealed record SpotReleaseResult(SpotReleaseOutcome Outcome, SpotResponse Spot)
{
    public const string NotHeldMessage = "Spot is not held by this booking.";
}
