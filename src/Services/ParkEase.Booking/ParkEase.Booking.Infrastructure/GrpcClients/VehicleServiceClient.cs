using Grpc.Core;
using Microsoft.Extensions.Logging;
using ParkEase.Booking.Application.DTOs;
using ParkEase.Booking.Application.Interfaces;
using ParkEase.Vehicle.Grpc;

namespace ParkEase.Booking.Infrastructure.GrpcClients;

/// <summary>
/// gRPC-based implementation of IVehicleServiceClient — replaces the deleted
/// HttpClients/VehicleServiceClient.cs (the last of Booking's three internal
/// HTTP clients; HttpClients/ has been removed entirely as a result). Same
/// pattern as GrpcClients/SpotServiceClient.cs and GrpcClients/LotServiceClient.cs.
/// </summary>
public sealed class VehicleServiceClient : IVehicleServiceClient
{
    private readonly VehicleService.VehicleServiceClient _grpc;
    private readonly ILogger<VehicleServiceClient> _logger;

    public VehicleServiceClient(VehicleService.VehicleServiceClient grpc, ILogger<VehicleServiceClient> logger)
    {
        _grpc   = grpc;
        _logger = logger;
    }

    public async Task<VehicleValidationDto?> ValidateAsync(Guid vehicleId, CancellationToken ct = default)
    {
        try
        {
            var request = new ValidateVehicleRequest { VehicleId = vehicleId.ToString() };
            var response = await _grpc.ValidateAsync(request, cancellationToken: ct);

            return new VehicleValidationDto(
                Guid.Parse(response.VehicleId),
                Guid.Parse(response.DriverId),
                response.VehicleType,
                response.IsElectric,
                response.IsActive,
                string.IsNullOrWhiteSpace(response.PlateNumber) ? null : response.PlateNumber);
        }
        catch (RpcException ex) when (ex.StatusCode == StatusCode.NotFound)
        {
            // Mirrors the old REST client's HttpStatusCode.NotFound -> null mapping.
            return null;
        }
        catch (RpcException ex)
        {
            _logger.LogError(ex, "gRPC call to Vehicle service failed for Validate({VehicleId})", vehicleId);
            throw;
        }
    }
}
