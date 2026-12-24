using ParkEase.ParkingLot.Domain.Enums;

namespace ParkEase.ParkingLot.Domain.Entities;

public class ParkingLotEntity
{
    public Guid     LotId           { get; private set; }
    public string   Name            { get; private set; } = string.Empty;
    public string   Address         { get; private set; } = string.Empty;
    public string   City            { get; private set; } = string.Empty;
    public double   Latitude        { get; private set; }
    public double   Longitude       { get; private set; }
    public string?  Description     { get; private set; }
    /// <summary>How many spots really exist and how many are free. Both are reported by the Spot service.</summary>
    public int      TotalSpots      { get; private set; }
    public int      AvailableSpots  { get; private set; }
    /// <summary>The number of spots the manager typed for the lot, if any. Informational only.</summary>
    public int?     PlannedSpots    { get; private set; }
    public decimal  MinPricePerHour { get; private set; }
    public decimal  MaxPricePerHour { get; private set; }
    public TimeOnly OpenTime        { get; private set; }
    public TimeOnly CloseTime       { get; private set; }
    /// <summary>
    /// Stored column kept for search, gRPC, Spot and Booking. True ONLY when
    /// <see cref="ApprovalStatus"/> is Approved; only Approve/Reject ever change it.
    /// </summary>
    public bool     IsApproved      { get; private set; }
    public ApprovalStatus ApprovalStatus { get; private set; } = ApprovalStatus.Pending;
    public bool     IsOpen         { get; private set; }
    public string?  ApprovalFeedback { get; private set; }
    public DateTime? ApprovedAt     { get; private set; }
    public DateTime? RejectedAt     { get; private set; }
    public Guid     ManagerId       { get; private set; }
    public DateTime CreatedAt       { get; private set; }
    public DateTime UpdatedAt       { get; private set; }
    /// <summary>Set when the lot was deleted. An archived lot is hidden from every query.</summary>
    public DateTime? ArchivedAt     { get; private set; }

    private ParkingLotEntity() { }

    public static ParkingLotEntity Create(
        string   name,
        string   address,
        string   city,
        double   latitude,
        double   longitude,
        int?     plannedSpots,
        decimal  minPricePerHour,
        decimal  maxPricePerHour,
        TimeOnly openTime,
        TimeOnly closeTime,
        Guid     managerId,
        string?  description = null)
    {
        if (string.IsNullOrWhiteSpace(name))         throw new ArgumentException("Name is required.");
        if (string.IsNullOrWhiteSpace(address))      throw new ArgumentException("Address is required.");
        if (string.IsNullOrWhiteSpace(city))         throw new ArgumentException("City is required.");
        if (plannedSpots <= 0)                       throw new ArgumentException("Total spots must be > 0.");
        if (minPricePerHour <= 0)                    throw new ArgumentException("Min price must be greater than 0.");
        if (maxPricePerHour < minPricePerHour)       throw new ArgumentException("Max price must be >= min price.");
        if (openTime == closeTime)                   throw new ArgumentException(SameTimesMessage);
        if (managerId == Guid.Empty)                 throw new ArgumentException("Manager ID is required.");

        var now = DateTime.UtcNow;
        return new ParkingLotEntity
        {
            LotId           = Guid.NewGuid(),
            Name            = name.Trim(),
            Address         = address.Trim(),
            City            = city.Trim().ToLowerInvariant(),
            Latitude        = latitude,
            Longitude       = longitude,
            TotalSpots      = 0,   // no spots have been added yet
            AvailableSpots  = 0,
            PlannedSpots    = plannedSpots,
            MinPricePerHour = minPricePerHour,
            MaxPricePerHour = maxPricePerHour,
            OpenTime        = openTime,
            CloseTime       = closeTime,
            ManagerId       = managerId,
            Description     = description?.Trim(),
            ApprovalStatus  = ApprovalStatus.Pending,
            IsApproved      = false,
            IsOpen         = false,
            CreatedAt       = now,
            UpdatedAt       = now
        };
    }

    public void Update(
        string   name,
        string   address,
        string   city,
        double   latitude,
        double   longitude,
        int?     plannedSpots,
        decimal  minPricePerHour,
        decimal  maxPricePerHour,
        TimeOnly openTime,
        TimeOnly closeTime,
        string?  description)
    {
        if (string.IsNullOrWhiteSpace(name))         throw new ArgumentException("Name is required.");
        if (string.IsNullOrWhiteSpace(address))      throw new ArgumentException("Address is required.");
        if (string.IsNullOrWhiteSpace(city))         throw new ArgumentException("City is required.");
        if (plannedSpots <= 0)                       throw new ArgumentException("Total spots must be > 0.");
        if (minPricePerHour <= 0)                    throw new ArgumentException("Min price must be greater than 0.");
        if (maxPricePerHour < minPricePerHour)       throw new ArgumentException("Max price must be >= min price.");
        if (openTime == closeTime)                   throw new ArgumentException(SameTimesMessage);

        Name            = name.Trim();
        Address         = address.Trim();
        City            = city.Trim().ToLowerInvariant();
        Latitude        = latitude;
        Longitude       = longitude;
        PlannedSpots    = plannedSpots ?? PlannedSpots;
        MinPricePerHour = minPricePerHour;
        MaxPricePerHour = maxPricePerHour;
        OpenTime        = openTime;
        CloseTime       = closeTime;
        Description     = description?.Trim();

        // A manager editing a rejected lot resubmits it for review: back to Pending,
        // never auto-approved, old feedback kept until the next decision. Editing a
        // Pending or Approved lot leaves its approval untouched.
        if (ApprovalStatus == ApprovalStatus.Rejected)
        {
            ApprovalStatus = ApprovalStatus.Pending;
            RejectedAt     = null;
        }

        UpdatedAt = DateTime.UtcNow;
    }

    public const string SameTimesMessage =
        "Closing time must differ from opening time. For a lot that never closes, use 00:00 to 23:59.";
    public const string NotPendingMessage = "Lot is not pending approval.";
    public const int    MaxFeedbackLength = 500;

    public void Approve(string? feedback = null)
    {
        if (ApprovalStatus != ApprovalStatus.Pending)
            throw new InvalidOperationException(NotPendingMessage);

        var now          = DateTime.UtcNow;
        ApprovalStatus   = ApprovalStatus.Approved;
        IsApproved       = true;
        ApprovalFeedback = feedback?.Trim();
        ApprovedAt       = now;
        RejectedAt       = null;
        UpdatedAt        = now;
    }

    public void Reject(string? feedback = null)
    {
        if (ApprovalStatus != ApprovalStatus.Pending)
            throw new InvalidOperationException(NotPendingMessage);

        var cleaned = NormalizeFeedback(feedback);

        var now          = DateTime.UtcNow;
        ApprovalStatus   = ApprovalStatus.Rejected;
        IsApproved       = false;
        IsOpen           = false;
        ApprovalFeedback = cleaned;
        RejectedAt       = now;
        UpdatedAt        = now;
    }

    /// <summary>Trims; empty becomes null; over 500 characters is an ArgumentException (HTTP 400).</summary>
    public static string? NormalizeFeedback(string? feedback)
    {
        var cleaned = feedback?.Trim();
        if (string.IsNullOrEmpty(cleaned))
            return null;

        if (cleaned.Length > MaxFeedbackLength)
            throw new ArgumentException($"Feedback must not exceed {MaxFeedbackLength} characters.");

        return cleaned;
    }

    public void ToggleOpen()
    {
        if (!IsApproved)
            throw new InvalidOperationException("Cannot open a lot that has not been approved.");

        IsOpen    = !IsOpen;
        UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>Deletes the lot for everyone, but keeps the row for its past bookings and payments.</summary>
    public void Archive()
    {
        ArchivedAt = DateTime.UtcNow;
        IsOpen     = false;
        UpdatedAt  = ArchivedAt.Value;
    }

    /// <summary>Takes over the counts of the Spot service. Returns false when nothing changed.</summary>
    public bool SetSpotCounts(int total, int available)
    {
        if (total < 0 || available < 0 || available > total)
            throw new ArgumentException("The spot counts are not valid.");

        if (total == TotalSpots && available == AvailableSpots)
            return false;

        TotalSpots     = total;
        AvailableSpots = available;
        UpdatedAt      = DateTime.UtcNow;
        return true;
    }

    public void DecrementAvailable()
    {
        if (AvailableSpots <= 0)
            throw new InvalidOperationException("No available spots.");

        AvailableSpots--;
        UpdatedAt = DateTime.UtcNow;
    }

    public void IncrementAvailable()
    {
        if (AvailableSpots >= TotalSpots)
            throw new InvalidOperationException("Available spots already at maximum.");

        AvailableSpots++;
        UpdatedAt = DateTime.UtcNow;
    }
}
