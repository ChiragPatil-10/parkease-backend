using ParkEase.Spot.Domain.Enums;

namespace ParkEase.Spot.Application.DTOs;

public sealed record BulkCreateSpotRequest(
    Guid   LotId,
    IEnumerable<CreateSpotItem> Spots);