namespace ParkEase.Booking.Application.DTOs;

public sealed record LotDto(
    Guid LotId,
    Guid ManagerId,
    bool IsApproved,
    bool IsOpen,
    int  TotalSpots,
    int  AvailableSpots,
    string? Name = null);
