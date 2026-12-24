using ParkEase.Spot.Domain.Enums;

namespace ParkEase.Spot.Application.DTOs;

public sealed record LotDto(
    Guid LotId,
    Guid ManagerId,
    bool IsApproved,
    bool IsOpen,
    int  TotalSpots,
    int  AvailableSpots);