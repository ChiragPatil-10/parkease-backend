using Grpc.Core;
using ParkEase.Booking.Application.DTOs;
using ParkEase.Booking.Application.Interfaces;
using ParkEase.Booking.Grpc;

namespace ParkEase.Booking.API.Services;

/// <summary>
/// gRPC entry point for Booking's internal active-bookings-check operation,
/// called by Vehicle over gRPC. Mirrors BookingController.ActiveCountInternal
/// — both delegate to the same <see cref="IBookingService"/>, so there is no
/// duplicated business logic between this and the REST controller.
///
/// Internal-service auth (X-Internal-Key) is enforced by
/// <see cref="Grpc.InternalKeyAuthInterceptor"/>, registered globally in
/// Program.cs — same pattern as every other server converted so far in this
/// migration.
/// </summary>
public sealed class ActiveBookingsGrpcService : ActiveBookingsService.ActiveBookingsServiceBase
{
    private readonly IBookingService _service;

    public ActiveBookingsGrpcService(IBookingService service)
    {
        _service = service;
    }

    public override async Task<ActiveBookingsCheckMessage> CheckActiveBookings(
        CheckActiveBookingsRequest request, ServerCallContext context)
    {
        var vehicleId = ParseGuid(request.VehicleId, nameof(request.VehicleId));

        return ToMessage(await _service.CheckActiveBookingsAsync(vehicleId, context.CancellationToken));
    }

    public override async Task<ActiveBookingsCheckMessage> CheckActiveLotBookings(
        CheckActiveLotBookingsRequest request, ServerCallContext context)
    {
        var lotId = ParseGuid(request.LotId, nameof(request.LotId));

        return ToMessage(await _service.CheckActiveLotBookingsAsync(lotId, context.CancellationToken));
    }

    public override async Task<GetBookingManagerResponse> GetBookingManager(
        GetBookingManagerRequest request, ServerCallContext context)
    {
        var bookingId = ParseGuid(request.BookingId, nameof(request.BookingId));

        var managerId = await _service.GetManagerIdAsync(bookingId, context.CancellationToken)
            ?? throw new RpcException(new Status(StatusCode.NotFound, "The booking or its lot was not found."));

        return new GetBookingManagerResponse { ManagerId = managerId.ToString() };
    }

    private static ActiveBookingsCheckMessage ToMessage(ActiveBookingsCheck result) => new()
    {
        HasActiveBookings  = result.HasActiveBookings,
        ActiveBookingCount = result.ActiveBookingCount,
    };

    private static Guid ParseGuid(string value, string fieldName)
    {
        if (!Guid.TryParse(value, out var parsed))
            throw new RpcException(new Status(StatusCode.InvalidArgument, $"'{fieldName}' is not a valid GUID."));

        return parsed;
    }
}
