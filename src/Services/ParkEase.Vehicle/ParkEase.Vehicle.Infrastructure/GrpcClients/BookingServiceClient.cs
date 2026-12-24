using Microsoft.Extensions.Logging;
using ParkEase.Booking.Grpc;
using ParkEase.Vehicle.Application.DTOs;
using ParkEase.Vehicle.Application.Interfaces;

namespace ParkEase.Vehicle.Infrastructure.GrpcClients;

/// <summary>
/// gRPC-based implementation of IBookingServiceClient — replaces the deleted
/// HttpClients/BookingServiceClient.cs (Vehicle's only internal HTTP client;
/// HttpClients/ has been removed entirely as a result).
///
/// No RpcException/NotFound handling needed here — CheckActiveBookings always
/// returns a result (see protos/booking.proto's comment), unlike the
/// Validate/GetLot/GetSpot-style calls in the other pairs.
/// </summary>
public sealed class BookingServiceClient : IBookingServiceClient
{
    private readonly ActiveBookingsService.ActiveBookingsServiceClient _grpc;
    private readonly ILogger<BookingServiceClient> _logger;

    public BookingServiceClient(
        ActiveBookingsService.ActiveBookingsServiceClient grpc,
        ILogger<BookingServiceClient> logger)
    {
        _grpc   = grpc;
        _logger = logger;
    }

    public async Task<ActiveBookingsCheck> CheckActiveBookingsAsync(Guid vehicleId, CancellationToken ct = default)
    {
        try
        {
            var request = new CheckActiveBookingsRequest { VehicleId = vehicleId.ToString() };
            var response = await _grpc.CheckActiveBookingsAsync(request, cancellationToken: ct);

            return new ActiveBookingsCheck(response.HasActiveBookings, response.ActiveBookingCount);
        }
        catch (Grpc.Core.RpcException ex)
        {
            _logger.LogError(
                ex, "gRPC call to Booking service failed for CheckActiveBookings({VehicleId})", vehicleId);
            throw;
        }
    }
}
