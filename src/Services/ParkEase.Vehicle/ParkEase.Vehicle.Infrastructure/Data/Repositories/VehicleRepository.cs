using Microsoft.EntityFrameworkCore;
using Npgsql;
using ParkEase.Vehicle.Domain.Entities;
using ParkEase.Vehicle.Domain.Interfaces;

namespace ParkEase.Vehicle.Infrastructure.Data.Repositories;

public sealed class VehicleRepository : IVehicleRepository
{
    private readonly VehicleDbContext _db;

    public VehicleRepository(VehicleDbContext db) => _db = db;

    public Task<VehicleEntity?> GetByIdAsync(Guid vehicleId, CancellationToken ct = default)
        => _db.Vehicles.FirstOrDefaultAsync(v => v.VehicleId == vehicleId, ct);

    public async Task<IEnumerable<VehicleEntity>> GetByDriverIdAsync(Guid driverId, CancellationToken ct = default)
        => await _db.Vehicles
                    .AsNoTracking()
                    .Where(v => v.DriverId == driverId)
                    .OrderBy(v => v.CreatedAt)
                    .ToListAsync(ct);

    public Task<bool> ExistsByPlateNumberAsync(string plateNumber, CancellationToken ct = default)
        => _db.Vehicles.AnyAsync(v => v.PlateNumber == plateNumber.Trim().ToUpperInvariant(), ct);

    public async Task AddAsync(VehicleEntity vehicle, CancellationToken ct = default)
    {
        await _db.Vehicles.AddAsync(vehicle, ct);
        try
        {
            await _db.SaveChangesAsync(ct);
        }
        // The service checks first; this covers two requests at the same moment.
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "ix_vehicles_plate_number"
        })
        {
            throw new InvalidOperationException($"A vehicle with plate number '{vehicle.PlateNumber}' is already registered.", ex); // HTTP 409
        }
    }

    public async Task UpdateAsync(VehicleEntity vehicle, CancellationToken ct = default)
    {
        _db.Vehicles.Update(vehicle);
        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Middleware maps this to HTTP 409
            throw;
        }
    }

    public async Task DeleteAsync(VehicleEntity vehicle, CancellationToken ct = default)
    {
        _db.Vehicles.Remove(vehicle);
        await _db.SaveChangesAsync(ct);
    }
}
