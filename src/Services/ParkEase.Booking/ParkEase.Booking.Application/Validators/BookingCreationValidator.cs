using System.Globalization;
using ParkEase.Booking.Application.DTOs;

namespace ParkEase.Booking.Application.Validators;

/// <summary>
/// Server-side rules for creating a booking, checked against the spot the
/// request refers to. Bad input throws <see cref="ArgumentException"/> (400);
/// an unavailable spot throws <see cref="InvalidOperationException"/> (409) —
/// both are mapped by ExceptionHandlingMiddleware.
///
/// The availability check is a fast fail only: the saga's reserve step is
/// still the final authority. This must never run for an idempotent replay —
/// BookingService looks the key up first.
/// </summary>
public sealed class BookingCreationValidator
{
    private const string AvailableStatus = "Available";

    private readonly BookingRulesOptions _options;
    private readonly TimeProvider        _clock;

    public BookingCreationValidator(BookingRulesOptions options, TimeProvider clock)
    {
        _options = options;
        _clock   = clock;
    }

    public void Validate(CreateBookingRequest req, SpotDto spot)
    {
        ValidateLot(req, spot);
        ValidateStartTime(req.StartTime);
        ValidateTotalAmount(req.TotalAmount, spot.PricePerHour);
        ValidateAvailability(spot);
    }

    private static void ValidateLot(CreateBookingRequest req, SpotDto spot)
    {
        if (req.LotId != spot.LotId)
            throw new ArgumentException("The lot does not match the selected spot.");
    }

    private void ValidateStartTime(DateTime startTime)
    {
        // Unspecified is treated as UTC — every timestamp in this system is UTC.
        var startUtc = startTime.Kind switch
        {
            DateTimeKind.Local => startTime.ToUniversalTime(),
            _                  => DateTime.SpecifyKind(startTime, DateTimeKind.Utc)
        };
        var now = _clock.GetUtcNow().UtcDateTime;

        if (startUtc < now.AddMinutes(-_options.ClockSkewMinutes))
            throw new ArgumentException("Start time cannot be in the past.");

        if (startUtc > now.AddHours(_options.MaxAdvanceHours))
            throw new ArgumentException(
                $"Start time cannot be more than {_options.MaxAdvanceHours} hours in the future.");
    }

    private void ValidateTotalAmount(decimal totalAmount, decimal pricePerHour)
    {
        // ParkEase has no free parking, and a payment of 0 cannot be made. A spot saved before the price
        // became required may still have 0: refuse it here, before the driver reaches the payment step.
        if (pricePerHour <= 0m)
            throw new InvalidOperationException("This spot has no price yet, so it cannot be booked. Choose another spot.");

        // decimal arithmetic: 50.00 % 12.50 and 50.00 / 12.50 are exact.
        if (totalAmount <= 0m || totalAmount % pricePerHour != 0m)
            throw AmountError(pricePerHour);

        var hours = totalAmount / pricePerHour;
        if (hours < 1m || hours > _options.MaxBookingHours)
            throw AmountError(pricePerHour);
    }

    private ArgumentException AmountError(decimal pricePerHour) =>
        new($"Total amount must equal the spot's price per hour ({pricePerHour.ToString("0.00", CultureInfo.InvariantCulture)}) " +
            $"multiplied by a whole number of hours between 1 and {_options.MaxBookingHours}.");

    private static void ValidateAvailability(SpotDto spot)
    {
        if (!string.Equals(spot.Status, AvailableStatus, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("This spot is not available.");
    }
}
