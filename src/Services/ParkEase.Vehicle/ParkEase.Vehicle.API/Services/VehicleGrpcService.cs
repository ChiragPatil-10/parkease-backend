using Grpc.Core;
using ParkEase.Vehicle.Application.DTOs;
using ParkEase.Vehicle.Application.Interfaces;
using ParkEase.Vehicle.Grpc;

namespace ParkEase.Vehicle.API.Services;

/// <summary>
/// gRPC entry point for Vehicle's internal validate operation, called by
/// Booking over gRPC. Mirrors VehicleController.ValidateInternal — both
/// delegate to the same <see cref="IVehicleService"/>, so there is no
/// duplicated business logic between this and the REST controller.
///
/// Internal-service auth (X-Internal-Key) is enforced by
/// <see cref="Grpc.InternalKeyAuthInterceptor"/>, registered globally in
/// Program.cs — same pattern as Spot's and ParkingLot's equivalents from
/// pairs 1 and 2/3 of this migration.
/// </summary>
public sealed class VehicleGrpcService : VehicleService.VehicleServiceBase
{
    private readonly IVehicleService _service;

    public VehicleGrpcService(IVehicleService service)
    {
        _service = service;
    }

    public override async Task<VehicleValidationMessage> Validate(
        ValidateVehicleRequest request, ServerCallContext context)
    {
        var vehicleId = ParseGuid(request.VehicleId, nameof(request.VehicleId));

        try
        {
            var result = await _service.ValidateAsync(vehicleId, context.CancellationToken);
            return ToMessage(result);
        }
        catch (KeyNotFoundException)
        {
            // Mirrors the old REST client's 404 -> null mapping.
            throw new RpcException(new Status(StatusCode.NotFound, $"Vehicle '{vehicleId}' was not found."));
        }
    }

    // ── Private helpers ──────────────────────────────────────────────────────

    private static Guid ParseGuid(string value, string fieldName)
    {
        if (!Guid.TryParse(value, out var parsed))
            throw new RpcException(new Status(StatusCode.InvalidArgument, $"'{fieldName}' is not a valid GUID."));

        return parsed;
    }

    private static VehicleValidationMessage ToMessage(VehicleValidationResponse v) => new()
    {
        VehicleId   = v.VehicleId.ToString(),
        DriverId    = v.DriverId.ToString(),
        VehicleType = v.VehicleType,
        IsElectric  = v.IsElectric,
        IsActive    = v.IsActive,
        PlateNumber = v.PlateNumber ?? string.Empty,
    };
}
