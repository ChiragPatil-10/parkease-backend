using ParkEase.Spot.Domain.Enums;

namespace ParkEase.Spot.Domain.Entities;

public sealed class ParkingSpot
{
    public Guid        SpotId        { get; private set; }
    public Guid        LotId         { get; private set; }
    public Guid        ManagerId     { get; private set; }
    public string      SpotNumber    { get; private set; } = string.Empty;
    public int         Floor         { get; private set; }
    public SpotType    SpotType      { get; private set; }
    public VehicleType VehicleType   { get; private set; }
    public SpotStatus  Status        { get; private set; }
    public bool        IsHandicapped { get; private set; }
    public bool        IsEvCharging  { get; private set; }
    public decimal     PricePerHour  { get; private set; }
    /// <summary>The booking that holds this spot (Reserved or Occupied). Null when Available, or for a legacy row reserved before this field existed.</summary>
    public Guid?       ReservedByBookingId { get; private set; }
    /// <summary>UTC time the current hold started. Null when Available, or for a legacy row.</summary>
    public DateTime?   ReservedAt    { get; private set; }
    public uint        XMin          { get; private set; } // PostgreSQL xmin concurrency token
    public DateTime    CreatedAt     { get; private set; }
    public DateTime    UpdatedAt     { get; private set; }

    private ParkingSpot() { }

    // ── Compatibility matrix ──────────────────────────────────────────────────
    private static readonly Dictionary<SpotType, VehicleType[]> CompatibilityMatrix = new()
    {
        [SpotType.Compact]   = [VehicleType.FourWheeler],
        [SpotType.Standard]  = [VehicleType.FourWheeler],
        [SpotType.Large]     = [VehicleType.FourWheeler, VehicleType.Heavy],
        [SpotType.Motorbike] = [VehicleType.TwoWheeler],
        [SpotType.EV]        = [VehicleType.FourWheeler, VehicleType.TwoWheeler],
    };

    private static void EnforceGuards(
        SpotType spotType, VehicleType vehicleType,
        bool isEvCharging, bool isHandicapped)
    {
        if (spotType == SpotType.EV && !isEvCharging)
            throw new ArgumentException("EV spots must have EV charging enabled.");

        if (spotType != SpotType.EV && isEvCharging)
            throw new ArgumentException("Only EV spots can have EV charging enabled.");

        if (spotType == SpotType.Motorbike && isHandicapped)
            throw new ArgumentException("Motorbike spots cannot be handicapped accessible.");

        if (!CompatibilityMatrix[spotType].Contains(vehicleType))
            throw new ArgumentException(
                $"VehicleType '{vehicleType}' is not compatible with SpotType '{spotType}'.");
    }

    public static ParkingSpot Create(
        Guid        lotId,
        Guid        managerId,
        string      spotNumber,
        int         floor,
        SpotType    spotType,
        VehicleType vehicleType,
        bool        isEvCharging,
        bool        isHandicapped,
        decimal     pricePerHour)
    {
        if (lotId == Guid.Empty)
            throw new ArgumentException("LotId is required.");
        if (managerId == Guid.Empty)
            throw new ArgumentException("ManagerId is required.");
        if (string.IsNullOrWhiteSpace(spotNumber))
            throw new ArgumentException("SpotNumber is required.");
        if (pricePerHour <= 0)
            throw new ArgumentException("Price per hour must be greater than 0.");

        EnforceGuards(spotType, vehicleType, isEvCharging, isHandicapped);

        var now = DateTime.UtcNow;
        return new ParkingSpot
        {
            SpotId        = Guid.NewGuid(),
            LotId         = lotId,
            ManagerId     = managerId,
            SpotNumber    = spotNumber.Trim().ToUpperInvariant(),
            Floor         = floor,
            SpotType      = spotType,
            VehicleType   = vehicleType,
            Status        = SpotStatus.Available,
            IsHandicapped = isHandicapped,
            IsEvCharging  = isEvCharging,
            PricePerHour  = pricePerHour,
            CreatedAt     = now,
            UpdatedAt     = now
        };
    }

    public void Update(
        SpotType    spotType,
        VehicleType vehicleType,
        bool        isEvCharging,
        bool        isHandicapped,
        decimal     pricePerHour,
        int         floor)
    {
        if (pricePerHour <= 0)
            throw new ArgumentException("Price per hour must be greater than 0.");

        EnforceGuards(spotType, vehicleType, isEvCharging, isHandicapped);

        SpotType      = spotType;
        VehicleType   = vehicleType;
        IsEvCharging  = isEvCharging;
        IsHandicapped = isHandicapped;
        PricePerHour  = pricePerHour;
        Floor         = floor;
        UpdatedAt     = DateTime.UtcNow;
    }

    /// <summary>
    /// Reserves the spot for a booking. Returns true when the status changed, false when the spot was
    /// already Reserved by this same booking (an idempotent retry: nothing changes, nothing to publish).
    /// A spot that is Reserved or Occupied by anyone else (or by an unknown holder) still throws.
    /// </summary>
    public bool Reserve(Guid? bookingId = null)
    {
        if (Status == SpotStatus.Reserved && bookingId.HasValue && ReservedByBookingId == bookingId)
            return false;

        if (Status != SpotStatus.Available)
            throw new InvalidOperationException("Spot can only be reserved from Available status.");

        var now             = DateTime.UtcNow;
        Status              = SpotStatus.Reserved;
        ReservedByBookingId = bookingId;
        ReservedAt          = now;
        UpdatedAt           = now;
        return true;
    }

    /// <summary>
    /// Occupies a reserved spot. Only the booking that holds the spot may occupy it; the guard is skipped when
    /// no booking id is given (admin or repair use) or the row has no recorded holder (legacy).
    /// Returns true when the status changed, false when this same booking already occupies the spot
    /// (an idempotent retry: nothing changes, nothing to publish).
    /// </summary>
    public bool Occupy(Guid? bookingId = null)
    {
        if (bookingId.HasValue && ReservedByBookingId.HasValue && ReservedByBookingId != bookingId)
            throw new InvalidOperationException("Spot is not held by this booking.");

        if (Status == SpotStatus.Occupied && bookingId.HasValue && ReservedByBookingId == bookingId)
            return false;

        if (Status != SpotStatus.Reserved)
            throw new InvalidOperationException("Spot can only be occupied from Reserved status.");

        Status    = SpotStatus.Occupied;
        UpdatedAt = DateTime.UtcNow;
        return true;
    }

    public void Release()
    {
        if (Status == SpotStatus.Available)
            throw new InvalidOperationException("Spot is already available.");
        Status              = SpotStatus.Available;
        ReservedByBookingId = null;
        ReservedAt          = null;
        UpdatedAt           = DateTime.UtcNow;
    }
}