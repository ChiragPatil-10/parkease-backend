using Grpc.Core;
using Microsoft.Extensions.Logging;
using ParkEase.Booking.Application.DTOs;
using ParkEase.Booking.Application.Interfaces;
using ParkEase.ParkingLot.Grpc;

namespace ParkEase.Booking.Infrastructure.GrpcClients;

/// <summary>
/// gRPC-based implementation of ILotServiceClient — replaces the deleted
/// HttpClients/LotServiceClient.cs. Interface contract UNCHANGED, only the
/// transport underneath changed from REST/JSON to gRPC. Same pattern as
/// GrpcClients/SpotServiceClient.cs (pair 1) — see that file for the fuller
/// explanation of what moved where (X-Internal-Key -> InternalKeyClientInterceptor).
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
                response.AvailableSpots,
                string.IsNullOrWhiteSpace(response.Name) ? null : response.Name);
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
