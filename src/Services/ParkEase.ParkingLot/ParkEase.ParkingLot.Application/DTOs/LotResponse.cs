namespace ParkEase.ParkingLot.Application.DTOs;

public sealed record LotResponse(
    Guid            LotId,
    string          Name,
    string          Address,
    string          City,
    double          Latitude,
    double          Longitude,
    int             TotalSpots,
    int             AvailableSpots,
    decimal         MinPricePerHour,
    decimal         MaxPricePerHour,
    TimeOnly        OpenTime,
    TimeOnly        CloseTime,
    bool            IsApproved,
    bool            IsOpen,
    string?         Description,
    string?         ApprovalFeedback,
    DateTime?       ApprovedAt,
    Guid            ManagerId,
    DateTime        CreatedAt,
    DateTime        UpdatedAt,
    string          ApprovalStatus,       // "Pending" | "Approved" | "Rejected"
    string?         ManagerName = null    // admin list endpoints only; null everywhere else
);
