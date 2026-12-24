using ParkEase.Booking.Grpc;
using ParkEase.ParkingLot.Application.Interfaces;

namespace ParkEase.ParkingLot.API.GrpcClients;

/// <summary>Asks Booking over gRPC. Errors are not swallowed, so a lot is never deleted on a guess.</summary>
public sealed class LotBookingsClient : ILotBookingsClient
{
    private static readonly TimeSpan CallTimeout = TimeSpan.FromSeconds(5);

    private readonly ActiveBookingsService.ActiveBookingsServiceClient _grpc;

    public LotBookingsClient(ActiveBookingsService.ActiveBookingsServiceClient grpc) => _grpc = grpc;

    public async Task<int> CountActiveAsync(Guid lotId, CancellationToken ct = default)
    {
        var response = await _grpc.CheckActiveLotBookingsAsync(
            new CheckActiveLotBookingsRequest { LotId = lotId.ToString() },
            deadline: DateTime.UtcNow.Add(CallTimeout),
            cancellationToken: ct);

        return response.ActiveBookingCount;
    }
}
