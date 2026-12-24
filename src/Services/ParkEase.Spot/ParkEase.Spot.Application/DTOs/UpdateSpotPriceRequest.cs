using ParkEase.Spot.Domain.Enums;

namespace ParkEase.Spot.Application.DTOs;

public sealed record UpdateSpotPriceRequest(decimal PricePerHour);
