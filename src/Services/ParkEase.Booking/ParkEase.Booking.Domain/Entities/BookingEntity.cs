using ParkEase.Booking.Domain.Enums;

namespace ParkEase.Booking.Domain.Entities;

/// <summary>
/// The booking aggregate. Behavior methods (Confirm/CheckIn/Complete/Cancel/MarkNoShow)
/// are intended to be called by the BookingFulfillmentStateMachine saga — they enforce
/// valid status transitions but otherwise contain no orchestration logic (no HTTP calls,
/// no event publishing). The saga owns the workflow; the entity owns its own invariants.
/// </summary>
public sealed class BookingEntity
{
    public Guid          BookingId      { get; private set; }
    public Guid          DriverId       { get; private set; }
    public Guid          LotId          { get; private set; }
    public Guid          SpotId         { get; private set; }
    public Guid          VehicleId      { get; private set; }
    public VehicleType   VehicleType    { get; private set; }
    public DateTime      StartTime      { get; private set; }
    public DateTime?     EndTime        { get; private set; }
    /// <summary>UTC end of the hours that were paid for. Null for bookings made before this was stored.</summary>
    public DateTime?     PaidUntil      { get; private set; }
    public decimal       TotalAmount    { get; private set; }
    public BookingStatus Status         { get; private set; }
    public string        IdempotencyKey { get; private set; } = string.Empty;
    public uint           XMin          { get; private set; } // PostgreSQL xmin concurrency token
    public DateTime      CreatedAt      { get; private set; }
    public DateTime      UpdatedAt      { get; private set; }

    // Snapshot taken once when the booking is created; never changed afterwards.
    public string?       LotName        { get; private set; }
    public string?       SpotNumber     { get; private set; }
    public string?       SpotType       { get; private set; }
    public string?       PlateNumber    { get; private set; }

    // Set when the booking is cancelled. The free-text reason is NOT stored here.
    public CancellationReason? CancelReason { get; private set; }

    private BookingEntity() { }

    public static BookingEntity Create(
        Guid        driverId,
        Guid        lotId,
        Guid        spotId,
        Guid        vehicleId,
        VehicleType vehicleType,
        DateTime    startTime,
        decimal     totalAmount,
        string      idempotencyKey,
        string?     lotName     = null,
        string?     spotNumber  = null,
        string?     spotType    = null,
        string?     plateNumber = null,
        int?        hours       = null)
    {
        if (driverId == Guid.Empty)
            throw new ArgumentException("DriverId is required.");
        if (lotId == Guid.Empty)
            throw new ArgumentException("LotId is required.");
        if (spotId == Guid.Empty)
            throw new ArgumentException("SpotId is required.");
        if (vehicleId == Guid.Empty)
            throw new ArgumentException("VehicleId is required.");
        if (totalAmount < 0)
            throw new ArgumentException("TotalAmount cannot be negative.");
        if (string.IsNullOrWhiteSpace(idempotencyKey))
            throw new ArgumentException("IdempotencyKey is required.");

        var now   = DateTime.UtcNow;
        var start = ToUtc(startTime);
        return new BookingEntity
        {
            BookingId      = Guid.NewGuid(),
            DriverId       = driverId,
            LotId          = lotId,
            SpotId         = spotId,
            VehicleId      = vehicleId,
            VehicleType    = vehicleType,
            StartTime      = start,
            PaidUntil      = hours is null ? null : start.AddHours(hours.Value),
            TotalAmount    = totalAmount,
            Status         = BookingStatus.Pending,
            IdempotencyKey = idempotencyKey.Trim(),
            CreatedAt      = now,
            UpdatedAt      = now,
            LotName        = lotName,
            SpotNumber     = spotNumber,
            SpotType       = spotType,
            PlateNumber    = plateNumber
        };
    }

    // ── Saga-driven transitions ───────────────────────────────────────────────

    /// <summary>Spot reserved + payment held — called when the saga reaches Confirmed.</summary>
    public void Confirm()
    {
        if (Status != BookingStatus.Pending)
            throw new InvalidOperationException($"Cannot confirm a booking in status '{Status}'.");

        Status    = BookingStatus.Confirmed;
        UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>Driver checked in at the gate — called synchronously from the checkin endpoint.</summary>
    public void CheckIn()
    {
        EnsureCanCheckIn();

        Status    = BookingStatus.CheckedIn;
        UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>
    /// Throws unless the booking can be checked in now. Call it before asking Spot to occupy the spot,
    /// so a refused check-in has no side effect.
    /// </summary>
    public void EnsureCanCheckIn()
    {
        if (Status != BookingStatus.Confirmed)
            throw new InvalidOperationException($"Cannot check in a booking in status '{Status}'.");
        if (PaidTimeHasEnded(DateTime.UtcNow))
            throw new InvalidOperationException("The paid time for this booking has ended, so you can no longer check in.");
    }

    /// <summary>True once the paid hours are over. Always false for an older booking without a stored end.</summary>
    public bool PaidTimeHasEnded(DateTime nowUtc) => PaidUntil is { } end && ToUtc(end) <= nowUtc;

    // Every timestamp in this system is UTC. The database returns them without a kind.
    private static DateTime ToUtc(DateTime value) => value.Kind == DateTimeKind.Local
        ? value.ToUniversalTime()
        : DateTime.SpecifyKind(value, DateTimeKind.Utc);

    /// <summary>Driver checked out — called when the saga reaches Completed.</summary>
    public void Complete(decimal finalAmount)
    {
        if (Status != BookingStatus.CheckedIn)
            throw new InvalidOperationException($"Cannot complete a booking in status '{Status}'.");
        if (finalAmount < 0)
            throw new ArgumentException("FinalAmount cannot be negative.");

        Status      = BookingStatus.Completed;
        // Check-in has no time window yet, so a driver can check out before the booked start.
        // EndTime must never be earlier than StartTime (a separate later item will add the window).
        var now = DateTime.UtcNow;
        EndTime     = now > StartTime ? now : StartTime;
        TotalAmount = finalAmount;
        UpdatedAt   = DateTime.UtcNow;
    }

    /// <summary>
    /// Cancellation/compensation path — valid from Pending, Confirmed, or CheckedIn.
    /// Terminal states (Completed/Cancelled/NoShow) cannot be cancelled.
    /// </summary>
    public void Cancel(string reason, CancellationReason code = CancellationReason.Other)
    {
        if (Status is BookingStatus.Completed or BookingStatus.Cancelled or BookingStatus.NoShow)
            throw new InvalidOperationException($"Cannot cancel a booking in status '{Status}'.");
        if (string.IsNullOrWhiteSpace(reason))
            throw new ArgumentException("Cancel reason is required.");

        Status       = BookingStatus.Cancelled;
        CancelReason = code;
        EndTime   = DateTime.UtcNow;
        UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>Driver never checked in — only valid from Confirmed.</summary>
    public void MarkNoShow()
    {
        if (Status != BookingStatus.Confirmed)
            throw new InvalidOperationException($"Cannot mark a booking in status '{Status}' as no-show.");

        Status    = BookingStatus.NoShow;
        EndTime   = DateTime.UtcNow;
        UpdatedAt = DateTime.UtcNow;
    }
}
