using ParkEase.Vehicle.Domain.Enums;

namespace ParkEase.Vehicle.Domain.Entities;

public sealed class VehicleEntity
{
    public Guid        VehicleId    { get; private set; }
    public Guid        DriverId     { get; private set; }
    public string      PlateNumber  { get; private set; } = string.Empty;
    public VehicleType VehicleType  { get; private set; }
    public string      Make         { get; private set; } = string.Empty;
    public string      Model        { get; private set; } = string.Empty;
    public bool        IsElectric   { get; private set; }
    public bool        IsActive     { get; private set; }
    public uint        XMin         { get; private set; } // PostgreSQL xmin concurrency token
    public DateTime    CreatedAt    { get; private set; }
    public DateTime    UpdatedAt    { get; private set; }

    private VehicleEntity() { }

    public static VehicleEntity Create(
        Guid        driverId,
        string      plateNumber,
        VehicleType vehicleType,
        string      make,
        string      model,
        bool        isElectric = false)
    {
        if (driverId == Guid.Empty)
            throw new ArgumentException("DriverId is required.");
        if (string.IsNullOrWhiteSpace(plateNumber))
            throw new ArgumentException("PlateNumber is required.");
        if (string.IsNullOrWhiteSpace(make))
            throw new ArgumentException("Make is required.");
        if (string.IsNullOrWhiteSpace(model))
            throw new ArgumentException("Model is required.");

        EnforceGuards(vehicleType, isElectric);

        var now = DateTime.UtcNow;
        return new VehicleEntity
        {
            VehicleId   = Guid.NewGuid(),
            DriverId    = driverId,
            PlateNumber = PlateNumberFormat.Normalize(plateNumber),
            VehicleType = vehicleType,
            Make        = make.Trim(),
            Model       = model.Trim(),
            IsElectric  = isElectric,
            IsActive    = true,
            CreatedAt   = now,
            UpdatedAt   = now
        };
    }

    /// <summary>
    /// Heavy vehicles cannot be marked electric — there's no heavy-EV charging
    /// story in this system (mirrors Spot's EnforceGuards pattern for SpotType.EV).
    /// </summary>
    private static void EnforceGuards(VehicleType vehicleType, bool isElectric)
    {
        if (isElectric && vehicleType == VehicleType.Heavy)
            throw new ArgumentException("Heavy vehicles cannot be marked as electric.");
    }

    public void Deactivate()
    {
        if (!IsActive)
            throw new InvalidOperationException("Vehicle is already inactive.");

        IsActive  = false;
        UpdatedAt = DateTime.UtcNow;
    }
}