using ParkEase.Booking.Application.DTOs;
using ParkEase.Booking.Application.Validators;

namespace ParkEase.Booking.Tests;

[TestFixture]
public class BookingCreationValidatorTests
{
    private static readonly DateTime Now = new(2026, 10, 27, 12, 0, 0, DateTimeKind.Utc);
    private static readonly Guid     LotId = Guid.NewGuid();

    private BookingCreationValidator _validator = null!;

    [SetUp]
    public void SetUp() =>
        _validator = new BookingCreationValidator(new BookingRulesOptions(), new FixedClock(Now));

    private static SpotDto Spot(decimal price = 20m, string status = "Available", Guid? lotId = null) =>
        new(Guid.NewGuid(), lotId ?? LotId, Guid.NewGuid(), "A2", 1, "Standard", "FourWheeler",
            status, false, false, price, Now, Now);

    private static CreateBookingRequest Request(
        Guid?     lotId = null, DateTime? start = null, decimal total = 20m) =>
        new(lotId ?? LotId, Guid.NewGuid(), Guid.NewGuid(), start ?? Now.AddMinutes(15), total, "key-1");

    private void Validate(CreateBookingRequest req, SpotDto spot) => _validator.Validate(req, spot);

    // ── a. lot must match the spot ───────────────────────────────────────────

    [Test]
    public void Lot_Matching_IsAccepted() =>
        Assert.DoesNotThrow(() => Validate(Request(), Spot()));

    [Test]
    public void Lot_Mismatch_IsRejected_As400()
    {
        var ex = Assert.Throws<ArgumentException>(() => Validate(Request(lotId: Guid.NewGuid()), Spot()))!;
        Assert.That(ex.Message, Is.EqualTo("The lot does not match the selected spot."));
    }

    // ── b. start time window ─────────────────────────────────────────────────

    [Test]
    public void StartTime_Now_IsAccepted() =>
        Assert.DoesNotThrow(() => Validate(Request(start: Now), Spot()));

    [Test]
    public void StartTime_ExactlyAtSkewLimit_IsAccepted() =>
        Assert.DoesNotThrow(() => Validate(Request(start: Now.AddMinutes(-2)), Spot()));

    [Test]
    public void StartTime_OneTickBeyondSkew_IsRejected()
    {
        var ex = Assert.Throws<ArgumentException>(
            () => Validate(Request(start: Now.AddMinutes(-2).AddTicks(-1)), Spot()))!;
        Assert.That(ex.Message, Is.EqualTo("Start time cannot be in the past."));
    }

    [Test]
    public void StartTime_ExactlyAtMaxAdvance_IsAccepted() =>
        Assert.DoesNotThrow(() => Validate(Request(start: Now.AddHours(24)), Spot()));

    [Test]
    public void StartTime_OneTickBeyondMaxAdvance_IsRejected()
    {
        var ex = Assert.Throws<ArgumentException>(
            () => Validate(Request(start: Now.AddHours(24).AddTicks(1)), Spot()))!;
        Assert.That(ex.Message, Is.EqualTo("Start time cannot be more than 24 hours in the future."));
    }

    [Test]
    public void StartTime_WithoutKind_IsTreatedAsUtc()
    {
        var unspecified = DateTime.SpecifyKind(Now.AddMinutes(15), DateTimeKind.Unspecified);
        Assert.DoesNotThrow(() => Validate(Request(start: unspecified), Spot()));
    }

    [Test]
    public void StartTime_Local_IsConvertedToUtcBeforeComparing()
    {
        var local = Now.AddMinutes(15).ToLocalTime();
        Assert.DoesNotThrow(() => Validate(Request(start: local), Spot()));
    }

    [Test]
    public void Limits_AreConfigurable()
    {
        var validator = new BookingCreationValidator(
            new BookingRulesOptions { ClockSkewMinutes = 10, MaxAdvanceHours = 2 }, new FixedClock(Now));

        Assert.DoesNotThrow(() => validator.Validate(Request(start: Now.AddMinutes(-10)), Spot()));
        var ex = Assert.Throws<ArgumentException>(
            () => validator.Validate(Request(start: Now.AddHours(2).AddTicks(1)), Spot()))!;
        Assert.That(ex.Message, Is.EqualTo("Start time cannot be more than 2 hours in the future."));
    }

    // ── c. totalAmount = price x whole hours (1..MaxBookingHours) ────────────

    [TestCase(20, 20)]
    [TestCase(20, 40)]
    [TestCase(20, 60)]
    [TestCase(20, 80)]
    [TestCase(12.50, 12.50)]
    [TestCase(12.50, 25.00)]
    [TestCase(12.50, 37.50)]
    [TestCase(12.50, 50.00)]
    [TestCase(0.10, 0.30)]   // 3 x 0.10 — exact in decimal, would drift in floating point
    [TestCase(33.33, 133.32)]
    public void Amount_PriceTimesWholeHours_IsAccepted(double price, double total) =>
        Assert.DoesNotThrow(() => Validate(
            Request(total: (decimal)total), Spot(price: (decimal)price)));

    [TestCase(20, 0)]          // zero hours
    [TestCase(20, -20)]        // negative
    [TestCase(20, 100)]        // 5 hours > max 4
    [TestCase(20, 30)]         // 1.5 hours
    [TestCase(20, 19.99)]
    [TestCase(20, 20.01)]
    [TestCase(12.50, 20)]
    [TestCase(12.50, 62.50)]   // 5 hours
    [TestCase(12.50, 18.75)]   // 1.5 hours
    public void Amount_NotAWholeNumberOfHoursInRange_IsRejected(double price, double total)
    {
        var ex = Assert.Throws<ArgumentException>(() => Validate(
            Request(total: (decimal)total), Spot(price: (decimal)price)))!;
        Assert.That(ex.Message, Does.StartWith("Total amount must equal the spot's price per hour"));
    }

    [Test]
    public void Amount_ErrorMessage_ShowsPriceAndMaxHours()
    {
        var ex = Assert.Throws<ArgumentException>(() => Validate(Request(total: 1m), Spot(price: 12.5m)))!;
        Assert.That(ex.Message, Is.EqualTo(
            "Total amount must equal the spot's price per hour (12.50) multiplied by a whole number of hours between 1 and 4."));
    }

    [Test]
    public void Amount_MaxBookingHours_IsConfigurable()
    {
        var validator = new BookingCreationValidator(
            new BookingRulesOptions { MaxBookingHours = 8 }, new FixedClock(Now));

        Assert.DoesNotThrow(() => validator.Validate(Request(total: 160m), Spot(price: 20m)));
        Assert.Throws<ArgumentException>(() => validator.Validate(Request(total: 180m), Spot(price: 20m)));
    }

    [Test]
    public void ASpotWithoutAPrice_CannotBeBooked_WhateverTheAmount()
    {
        // 409, not 400: the driver did nothing wrong, the spot is not ready.
        Assert.Throws<InvalidOperationException>(() => Validate(Request(total: 0m), Spot(price: 0m)));
        Assert.Throws<InvalidOperationException>(() => Validate(Request(total: 5m), Spot(price: 0m)));
    }

    // ── d. spot must be Available ────────────────────────────────────────────

    [Test]
    public void Spot_Available_IsAccepted() =>
        Assert.DoesNotThrow(() => Validate(Request(), Spot(status: "Available")));

    [TestCase("Reserved")]
    [TestCase("Occupied")]
    public void Spot_NotAvailable_IsRejected_As409(string status)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Validate(Request(), Spot(status: status)))!;
        Assert.That(ex.Message, Is.EqualTo("This spot is not available."));
    }

    [Test]
    public void BadInput_IsReportedBeforeAvailability()
    {
        // A client bug (wrong lot) is a 400 even if the spot also happens to be taken.
        Assert.Throws<ArgumentException>(
            () => Validate(Request(lotId: Guid.NewGuid()), Spot(status: "Reserved")));
    }
}

internal sealed class FixedClock : TimeProvider
{
    private readonly DateTimeOffset _now;
    public FixedClock(DateTime utcNow) => _now = new DateTimeOffset(utcNow, TimeSpan.Zero);
    public override DateTimeOffset GetUtcNow() => _now;
}
