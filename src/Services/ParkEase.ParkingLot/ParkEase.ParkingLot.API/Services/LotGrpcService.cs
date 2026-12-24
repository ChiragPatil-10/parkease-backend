using Grpc.Core;
using ParkEase.ParkingLot.Application.DTOs;
using ParkEase.ParkingLot.Application.Interfaces;
using ParkEase.ParkingLot.Grpc;

namespace ParkEase.ParkingLot.API.Services;

/// <summary>
/// gRPC entry point for ParkingLot's internal lookup + availability
/// operations, called by both Booking and Spot over gRPC. Mirrors
/// ParkingLotController's GetById/DecrementAvailable/IncrementAvailable —
/// all three delegate to the same <see cref="IParkingLotService"/>, so there
/// is no duplicated business logic between this and the REST controller.
///
/// Internal-service auth (X-Internal-Key) is enforced by
/// <see cref="Grpc.InternalKeyAuthInterceptor"/>, registered globally in
/// Program.cs — same separation of concerns ParkingLotController had via
/// ValidateInternalKey, moved to gRPC's interceptor pipeline.
/// </summary>
public sealed class LotGrpcService : LotService.LotServiceBase
{
    private readonly IParkingLotService _service;

    public LotGrpcService(IParkingLotService service)
    {
        _service = service;
    }

    public override async Task<LotMessage> GetLot(GetLotRequest request, ServerCallContext context)
    {
        var lotId = ParseGuid(request.LotId, nameof(request.LotId));

        try
        {
            var result = await _service.GetByIdAsync(lotId, context.CancellationToken);
            return ToMessage(result);
        }
        catch (KeyNotFoundException)
        {
            // Mirrors both existing REST clients' 404 -> null mapping.
            throw new RpcException(new Status(StatusCode.NotFound, $"Parking lot '{lotId}' was not found."));
        }
    }

    public override async Task<LotAvailabilityResponse> DecrementAvailable(
        LotAvailabilityRequest request, ServerCallContext context)
    {
        var lotId = ParseGuid(request.LotId, nameof(request.LotId));
        var available = await _service.DecrementAvailableAsync(lotId, context.CancellationToken);
        return new LotAvailabilityResponse { AvailableSpots = available };
    }

    public override async Task<LotAvailabilityResponse> IncrementAvailable(
        LotAvailabilityRequest request, ServerCallContext context)
    {
        var lotId = ParseGuid(request.LotId, nameof(request.LotId));
        var available = await _service.IncrementAvailableAsync(lotId, context.CancellationToken);
        return new LotAvailabilityResponse { AvailableSpots = available };
    }

    public override async Task<LotAvailabilityResponse> SetSpotCounts(
        SetSpotCountsRequest request, ServerCallContext context)
    {
        var lotId = ParseGuid(request.LotId, nameof(request.LotId));
        try
        {
            var available = await _service.SetSpotCountsAsync(
                lotId, request.TotalSpots, request.AvailableSpots, context.CancellationToken);
            return new LotAvailabilityResponse { AvailableSpots = available };
        }
        catch (KeyNotFoundException)
        {
            throw new RpcException(new Status(StatusCode.NotFound, $"Parking lot '{lotId}' was not found."));
        }
    }

    // ── Private helpers ──────────────────────────────────────────────────────

    private static Guid ParseGuid(string value, string fieldName)
    {
        if (!Guid.TryParse(value, out var parsed))
            throw new RpcException(new Status(StatusCode.InvalidArgument, $"'{fieldName}' is not a valid GUID."));

        return parsed;
    }

    // Deliberately only maps the subset of LotResponse both callers' LotDto
    // need — see lot.proto's comment on LotMessage.
    private static LotMessage ToMessage(LotResponse l) => new()
    {
        LotId          = l.LotId.ToString(),
        ManagerId      = l.ManagerId.ToString(),
        IsApproved     = l.IsApproved,
        IsOpen         = l.IsOpen,
        TotalSpots     = l.TotalSpots,
        AvailableSpots = l.AvailableSpots,
        Name           = l.Name ?? string.Empty,
    };
}
