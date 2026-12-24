using Grpc.Core;
using Microsoft.Extensions.Logging;
using ParkEase.Booking.Application.DTOs;
using ParkEase.Booking.Application.Interfaces;
using ParkEase.Spot.Grpc;

namespace ParkEase.Booking.Infrastructure.GrpcClients;

/// <summary>
/// gRPC-based implementation of ISpotServiceClient — replaces the deleted
/// HttpClients/SpotServiceClient.cs. The interface contract is UNCHANGED;
/// only the transport underneath it changed from REST/JSON to gRPC, per
/// ParkEase's ongoing internal-call migration (see GRPC_MIGRATION.md once
/// that file exists — created in the mTLS follow-up phase).
///
/// X-Actor-Id, previously a per-request HTTP header, is now business data on
/// the SpotTransitionRequest proto message itself (actor_id field) —
/// see protos/spot.proto for why that's message data rather than metadata.
/// X-Internal-Key, previously a default HttpClient header, is now attached
/// per-call via InternalKeyClientInterceptor (registered for every internal
/// channel in ServiceCollectionExtensions.cs).
/// </summary>
public sealed class SpotServiceClient : ISpotServiceClient
{
    // A hung Spot call must not block the single-message saga endpoint. A timeout surfaces as an
    // RpcException (DeadlineExceeded), i.e. like any other failure of the call.
    private static readonly TimeSpan CallDeadline = TimeSpan.FromSeconds(10);

    private readonly SpotService.SpotServiceClient _grpc;
    private readonly ILogger<SpotServiceClient> _logger;

    public SpotServiceClient(SpotService.SpotServiceClient grpc, ILogger<SpotServiceClient> logger)
    {
        _grpc   = grpc;
        _logger = logger;
    }

    public async Task<SpotDto> ReserveAsync(Guid spotId, Guid actorId, Guid bookingId, CancellationToken ct = default)
        => await TransitionAsync(_grpc.ReserveAsync, spotId, actorId, bookingId, "reserve", ct);

    public async Task<SpotDto> OccupyAsync(Guid spotId, Guid actorId, Guid bookingId, CancellationToken ct = default)
    {
        try
        {
            return await TransitionAsync(_grpc.OccupyAsync, spotId, actorId, bookingId, "occupy", ct);
        }
        catch (RpcException ex) when (ex.StatusCode is StatusCode.FailedPrecondition or StatusCode.Aborted)
        {
            // The spot is not in a state this booking can occupy. A conflict (409), not a server error.
            throw new InvalidOperationException("This spot cannot be checked in to right now. Please refresh and try again.", ex);
        }
    }

    public async Task<SpotDto> ReleaseAsync(Guid spotId, Guid actorId, Guid bookingId, CancellationToken ct = default)
    {
        try
        {
            return await TransitionAsync(_grpc.ReleaseAsync, spotId, actorId, bookingId, "release", ct);
        }
        catch (RpcException ex) when (ex.StatusCode == StatusCode.FailedPrecondition)
        {
            // Spot refused because another booking holds the spot. Not a failure of this booking's release.
            throw new SpotNotHeldException(spotId, bookingId);
        }
    }

    public async Task<SpotDto?> GetSpotAsync(Guid spotId, CancellationToken ct = default)
    {
        try
        {
            var request = new GetSpotRequest { SpotId = spotId.ToString() };
            var response = await _grpc.GetSpotAsync(request, cancellationToken: ct);
            return ToDto(response);
        }
        catch (RpcException ex) when (ex.StatusCode == StatusCode.NotFound)
        {
            // Mirrors the old REST client's HttpStatusCode.NotFound -> null mapping.
            return null;
        }
        catch (RpcException ex)
        {
            _logger.LogError(ex, "gRPC call to Spot service failed for GetSpot({SpotId})", spotId);
            throw;
        }
    }

    // ── Private helpers ──────────────────────────────────────────────────────

    private async Task<SpotDto> TransitionAsync(
        Func<SpotTransitionRequest, CallOptions, AsyncUnaryCall<SpotMessage>> call,
        Guid spotId,
        Guid actorId,
        Guid? bookingId,
        string operationName,
        CancellationToken ct)
    {
        try
        {
            var request = new SpotTransitionRequest
            {
                SpotId    = spotId.ToString(),
                ActorId   = actorId.ToString(),
                // proto3 string: left empty when there is no booking, which Spot reads as "none"
                BookingId = bookingId?.ToString() ?? string.Empty,
            };

            var response = await call(request, new CallOptions(deadline: DateTime.UtcNow.Add(CallDeadline), cancellationToken: ct));
            return ToDto(response);
        }
        catch (RpcException ex)
        {
            _logger.LogError(
                ex, "gRPC {Operation} failed for spot {SpotId}, actor {ActorId} — status {Status}",
                operationName, spotId, actorId, ex.StatusCode);
            throw;
        }
    }

    private static SpotDto ToDto(SpotMessage m) => new(
        SpotId:        Guid.Parse(m.SpotId),
        LotId:         Guid.Parse(m.LotId),
        ManagerId:     Guid.Parse(m.ManagerId),
        SpotNumber:    m.SpotNumber,
        Floor:         m.Floor,
        SpotType:      m.SpotType,
        VehicleType:   m.VehicleType,
        Status:        m.Status,
        IsHandicapped: m.IsHandicapped,
        IsEvCharging:  m.IsEvCharging,
        PricePerHour:  decimal.Parse(m.PricePerHour, System.Globalization.CultureInfo.InvariantCulture),
        CreatedAt:     DateTime.Parse(m.CreatedAt, null, System.Globalization.DateTimeStyles.RoundtripKind),
        UpdatedAt:     DateTime.Parse(m.UpdatedAt, null, System.Globalization.DateTimeStyles.RoundtripKind));
}
