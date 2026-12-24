namespace ParkEase.Booking.Application.Validators;

/// <summary>
/// Limits for booking creation, bound from the "BookingRules" configuration section.
/// </summary>
public sealed class BookingRulesOptions
{
    public const string SectionName = "BookingRules";

    /// <summary>How far in the past a start time may be (client/server clock difference).</summary>
    public int ClockSkewMinutes { get; set; } = 2;

    /// <summary>How far ahead a booking may start.</summary>
    public int MaxAdvanceHours { get; set; } = 24;

    /// <summary>Longest bookable duration, in whole hours.</summary>
    public int MaxBookingHours { get; set; } = 4;

    /// <summary>
    /// How long a booking may stay Pending (awaiting payment) before it is cancelled and its
    /// spot released. 0 or less turns the sweeper off.
    /// </summary>
    public int PaymentTimeoutMinutes { get; set; } = 15;

    /// <summary>How often confirmed bookings are checked for drivers who never arrived. 0 or less turns this off.</summary>
    public int NoShowSweepIntervalSeconds { get; set; } = 60;

    /// <summary>How often the sweeper looks for unpaid bookings that have timed out.</summary>
    public int PaymentSweepIntervalSeconds { get; set; } = 60;
}
