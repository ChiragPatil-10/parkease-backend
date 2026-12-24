using ParkEase.ParkingLot.Domain.Enums;
 
namespace ParkEase.ParkingLot.Application.DTOs;
public sealed record ApproveLotRequest(string? Feedback = null);
