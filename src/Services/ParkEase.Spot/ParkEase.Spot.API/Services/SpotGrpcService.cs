using Grpc.Core;
using Microsoft.EntityFrameworkCore;
using ParkEase.Spot.Application.DTOs;
using ParkEase.Spot.Application.Interfaces;
using ParkEase.Spot.Grpc;

namespace ParkEase.Spot.API.Services;

/// <summary>
/// gRPC entry point for Spot's internal transition + lookup operations, called
/// by Booking over gRPC. Mirrors SpotController's Reserve/Occupy/Release/GetById
/// exactly — both delegate to the same <see cref="ISpotService"/>, so there is
/// no duplicated business logic between this and the REST controller.
///
/// Internal-service auth (X-Internal-Key) is enforced by
/// <see cref="InternalKeyAuthInterceptor"/>, registered globally for this
/// service in Program.cs — NOT re-checked here, same separation of concerns
/// SpotController had via ValidateInternalKey, just moved to gRPC's
/// interceptor pipeline instead of a per-action header check.
/// </summary>
public sealed class SpotGrpcService : SpotService.SpotServiceBase
{
    private readonly ISpotService _service;
    private readonly ILogger<SpotGrpcService> _logger;

    public SpotGrpcService(ISpotService service, ILogger<SpotGrpcService> logger)
    {
        _service = service;
        _logger  = logger;
    }

    public override async Task<SpotMessage> Reserve(SpotTransitionRequest request, ServerCallContext context)
    {
        var spotId  = ParseGuid(request.SpotId, nameof(request.SpotId));
        var actorId = ParseGuid(request.ActorId, nameof(request.ActorId));

        var bookingId = ParseOptionalGuid(request.BookingId, nameof(request.BookingId));

        var result = await _service.ReserveAsync(spotId, actorId, bookingId, GetPeerAddress(context), context.CancellationToken);
        return ToMessage(result);
    }

    public override async Task<SpotMessage> Occupy(SpotTransitionRequest request, ServerCallContext context)
    {
        var spotId  = ParseGuid(request.SpotId, nameof(request.SpotId));
        var actorId = ParseGuid(request.ActorId, nameof(request.ActorId));

        var bookingId = ParseOptionalGuid(request.BookingId, nameof(request.BookingId));

        try
        {
            var result = await _service.OccupyAsync(spotId, actorId, bookingId, GetPeerAddress(context), context.CancellationToken);
            return ToMessage(result);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new RpcException(new Status(StatusCode.Aborted, "Spot was modified concurrently."));
        }
        catch (InvalidOperationException ex)
        {
            // Wrong state or wrong holder. Without this mapping the caller only sees Unknown (a 500).
            throw new RpcException(new Status(StatusCode.FailedPrecondition, ex.Message));
        }
    }

    public override async Task<SpotMessage> Release(SpotTransitionRequest request, ServerCallContext context)
    {
        var spotId  = ParseGuid(request.SpotId, nameof(request.SpotId));
        var actorId = ParseGuid(request.ActorId, nameof(request.ActorId));

        var bookingId = ParseOptionalGuid(request.BookingId, nameof(request.BookingId));

        var result = await _service.ReleaseAsync(spotId, actorId, bookingId, GetPeerAddress(context), context.CancellationToken);

        // Another booking holds the spot: nothing was changed. FailedPrecondition with a fixed message is
        // the "not held by this booking" result; Booking's client maps it to SpotNotHeldException.
        if (result.Outcome == SpotReleaseOutcome.NotHeld)
            throw new RpcException(new Status(StatusCode.FailedPrecondition, SpotReleaseResult.NotHeldMessage));

        // Released and AlreadyAvailable are both plain successes (Release is idempotent).
        return ToMessage(result.Spot);
    }

    public override async Task<SpotMessage> GetSpot(GetSpotRequest request, ServerCallContext context)
    {
        var spotId = ParseGuid(request.SpotId, nameof(request.SpotId));

        try
        {
            var result = await _service.GetByIdAsync(spotId, context.CancellationToken);
            return ToMessage(result);
        }
        catch (KeyNotFoundException)
        {
            // Mirrors the old REST client's 404 -> null mapping: the gRPC
            // client (Booking side) catches this status and returns null,
            // matching ISpotServiceClient.GetSpotAsync's existing contract.
            throw new RpcException(new Status(StatusCode.NotFound, $"Spot '{spotId}' was not found."));
        }
    }

    // ── Private helpers ──────────────────────────────────────────────────────

    private static Guid ParseGuid(string value, string fieldName)
    {
        if (!Guid.TryParse(value, out var parsed))
            throw new RpcException(new Status(StatusCode.InvalidArgument, $"'{fieldName}' is not a valid GUID."));

        return parsed;
    }

    /// <summary>The optional booking_id field: empty or missing means "none", anything else must be a Guid.</summary>
    private static Guid? ParseOptionalGuid(string value, string fieldName)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        return ParseGuid(value, fieldName);
    }

    private static string? GetPeerAddress(ServerCallContext context)
        => context.Peer; // best-effort equivalent of HttpContext.Connection.RemoteIpAddress used by the REST controller

    private static SpotMessage ToMessage(SpotResponse s) => new()
    {
        SpotId        = s.SpotId.ToString(),
        LotId         = s.LotId.ToString(),
        ManagerId     = s.ManagerId.ToString(),
        SpotNumber    = s.SpotNumber,
        Floor         = s.Floor,
        SpotType      = s.SpotType,
        VehicleType   = s.VehicleType,
        Status        = s.Status,
        IsHandicapped = s.IsHandicapped,
        IsEvCharging  = s.IsEvCharging,
        PricePerHour  = s.PricePerHour.ToString(System.Globalization.CultureInfo.InvariantCulture),
        CreatedAt     = s.CreatedAt.ToString("O"),
        UpdatedAt     = s.UpdatedAt.ToString("O"),
    };
}
