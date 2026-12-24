using Grpc.Core;
using Microsoft.Extensions.Logging;
using ParkEase.Spot.Application.DTOs;
using ParkEase.Spot.Application.Interfaces;
using ParkEase.ParkingLot.Grpc;

namespace ParkEase.Spot.Infrastructure.GrpcClients;

/// <summary>
/// gRPC-based implementation of Spot's ILotServiceClient — replaces the
/// deleted HttpClients/LotServiceClient.cs. Interface contract UNCHANGED.
/// This is the third of three implementations of lot.proto's client side
/// (alongside Booking.Infrastructure's independent copy) talking to the one
/// ParkingLot.API gRPC server — see lot.proto's header comment.
/// </summary>
public sealed class LotServiceClient : ILotServiceClient
{
    private readonly LotService.LotServiceClient _grpc;
    private readonly ILogger<LotServiceClient> _logger;

    public LotServiceClient(LotService.LotServiceClient grpc, ILogger<LotServiceClient> logger)
    {
        _grpc   = grpc;
        _logger = logger;
    }

    public async Task<LotDto?> GetLotAsync(Guid lotId, CancellationToken ct = default)
    {
        try
        {
            var request = new GetLotRequest { LotId = lotId.ToString() };
            var response = await _grpc.GetLotAsync(request, cancellationToken: ct);

            return new LotDto(
                Guid.Parse(response.LotId),
                Guid.Parse(response.ManagerId),
                response.IsApproved,
                response.IsOpen,
                response.TotalSpots,
                response.AvailableSpots);
        }
        catch (RpcException ex) when (ex.StatusCode == StatusCode.NotFound)
        {
            // Mirrors the old REST client's HttpStatusCode.NotFound -> null mapping.
            return null;
        }
        catch (RpcException ex)
        {
            _logger.LogError(ex, "gRPC call to ParkingLot service failed for GetLot({LotId})", lotId);
            throw;
        }
    }

    public async Task DecrementAvailableAsync(Guid lotId, CancellationToken ct = default)
    {
        var request = new LotAvailabilityRequest { LotId = lotId.ToString() };
        await _grpc.DecrementAvailableAsync(request, cancellationToken: ct);
    }

    public async Task IncrementAvailableAsync(Guid lotId, CancellationToken ct = default)
    {
        var request = new LotAvailabilityRequest { LotId = lotId.ToString() };
        await _grpc.IncrementAvailableAsync(request, cancellationToken: ct);
    }
}
