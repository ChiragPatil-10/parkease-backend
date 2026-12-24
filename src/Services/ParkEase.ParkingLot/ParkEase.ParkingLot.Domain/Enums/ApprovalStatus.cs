namespace ParkEase.ParkingLot.Domain.Enums;

/// <summary>Where a lot is in the admin approval flow. Stored as a string column.</summary>
public enum ApprovalStatus
{
    Pending,
    Approved,
    Rejected
}
