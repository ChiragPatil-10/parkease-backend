using ParkEase.ParkingLot.Domain.Enums;
 
namespace ParkEase.ParkingLot.Application.DTOs;

public sealed record PagedResponse<T>(
    IEnumerable<T> Items,
    int TotalCount,
    int Page,
    int PageSize,
    int TotalPages);