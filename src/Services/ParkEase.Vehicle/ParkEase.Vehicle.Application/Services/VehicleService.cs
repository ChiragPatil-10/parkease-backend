using AutoMapper;
using Microsoft.Extensions.Logging;
using ParkEase.Vehicle.Application.DTOs;
using ParkEase.Vehicle.Application.Exceptions;
using ParkEase.Vehicle.Application.Interfaces;
using ParkEase.Vehicle.Domain;
using ParkEase.Vehicle.Domain.Entities;
using ParkEase.Vehicle.Domain.Events;
using ParkEase.Vehicle.Domain.Interfaces;

namespace ParkEase.Vehicle.Application.Services;

public sealed class VehicleService : IVehicleService
{
    private readonly IVehicleRepository       _repo;
    private readonly IBookingServiceClient    _bookingClient;
    private readonly IEventPublisher          _events;
    private readonly IMapper                  _mapper;
    private readonly ILogger<VehicleService>  _logger;

    public VehicleService(
        IVehicleRepository       repo,
        IBookingServiceClient    bookingClient,
        IEventPublisher          events,
        IMapper                  mapper,
        ILogger<VehicleService>  logger)
    {
        _repo          = repo;
        _bookingClient = bookingClient;
        _events        = events;
        _mapper        = mapper;
        _logger        = logger;
    }

    // ── Create ─────────────────────────────────────────────────────────────────

    public async Task<VehicleResponse> CreateAsync(
        Guid driverId, CreateVehicleRequest req, CancellationToken ct = default)
    {
        var normalizedPlate = PlateNumberFormat.Normalize(req.PlateNumber);

        if (await _repo.ExistsByPlateNumberAsync(normalizedPlate, ct))
            throw new InvalidOperationException($"A vehicle with plate number '{normalizedPlate}' is already registered.");

        var vehicle = VehicleEntity.Create(
            driverId,
            normalizedPlate,
            req.VehicleType,
            req.Make,
            req.Model,
            req.IsElectric);

        await _repo.AddAsync(vehicle, ct);

        _logger.LogInformation("Vehicle {VehicleId} registered for driver {DriverId}", vehicle.VehicleId, driverId);

        return _mapper.Map<VehicleResponse>(vehicle);
    }

    // ── Read ───────────────────────────────────────────────────────────────────

    public async Task<IEnumerable<VehicleResponse>> GetByDriverAsync(Guid driverId, CancellationToken ct = default)
    {
        var vehicles = await _repo.GetByDriverIdAsync(driverId, ct);
        return _mapper.Map<IEnumerable<VehicleResponse>>(vehicles);
    }

    public async Task<VehicleResponse> GetByIdAsync(
        Guid vehicleId, Guid requesterId, bool isInternal, CancellationToken ct = default)
    {
        var vehicle = await GetOrThrowAsync(vehicleId, ct);

        if (!isInternal)
            EnsureOwnership(vehicle, requesterId);

        return _mapper.Map<VehicleResponse>(vehicle);
    }

    public async Task<VehicleValidationResponse> ValidateAsync(Guid vehicleId, CancellationToken ct = default)
    {
        var vehicle = await GetOrThrowAsync(vehicleId, ct);
        return _mapper.Map<VehicleValidationResponse>(vehicle);
    }

    // ── Delete ─────────────────────────────────────────────────────────────────

    public async Task DeleteAsync(Guid vehicleId, Guid driverId, bool confirm, CancellationToken ct = default)
    {
        var vehicle = await GetOrThrowAsync(vehicleId, ct);
        EnsureOwnership(vehicle, driverId);

        // Step 1 — block accidental deletes: check for active (Pending/Confirmed) bookings.
        if (!confirm)
        {
            var activeBookings = await _bookingClient.CheckActiveBookingsAsync(vehicleId, ct);

            if (activeBookings.HasActiveBookings)
                throw new InvalidOperationException(
                    "This vehicle has an upcoming booking — deleting it will cancel that booking. " +
                    "Resend the request with confirm=true to proceed.");
        }

        // Step 2 — commit the delete first, then publish, mirroring ParkingLotService's
        // delete-then-publish sequencing (DB write is the source of truth; the event is best-effort).
        await _repo.DeleteAsync(vehicle, ct);

        _logger.LogInformation("Vehicle {VehicleId} deleted for driver {DriverId}", vehicleId, driverId);

        var deactivatedAt = DateTime.UtcNow;
        await _events.PublishAsync(
            new VehicleDeactivatedEvent(vehicle.VehicleId, vehicle.DriverId, vehicle.PlateNumber, deactivatedAt, deactivatedAt),
            ct);
    }

    // ── Private helpers ────────────────────────────────────────────────────────

    private async Task<VehicleEntity> GetOrThrowAsync(Guid vehicleId, CancellationToken ct)
        => await _repo.GetByIdAsync(vehicleId, ct)
           ?? throw new KeyNotFoundException($"Vehicle '{vehicleId}' not found.");

    private static void EnsureOwnership(VehicleEntity vehicle, Guid requesterId)
    {
        if (vehicle.DriverId != requesterId)
            throw new NotOwnerException("You do not own this vehicle.");
    }
}