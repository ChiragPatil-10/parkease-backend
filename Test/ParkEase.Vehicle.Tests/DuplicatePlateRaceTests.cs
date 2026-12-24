using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;
using ParkEase.Vehicle.Domain.Entities;
using ParkEase.Vehicle.Domain.Enums;
using ParkEase.Vehicle.Infrastructure.Data;
using ParkEase.Vehicle.Infrastructure.Data.Repositories;

namespace ParkEase.Vehicle.Tests;

/// <summary>Two requests registering the same plate at once: the loser gets a conflict (409), not a server error (BE-013).</summary>
[TestFixture]
public class DuplicatePlateRaceTests
{
    /// <summary>Fails the save the way Npgsql reports a unique violation, before any connection is opened.</summary>
    private sealed class UniqueViolation(string constraint) : SaveChangesInterceptor
    {
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken ct = default)
            => throw new DbUpdateException("save failed", new PostgresException(
                "duplicate key", "ERROR", "ERROR", PostgresErrorCodes.UniqueViolation, constraintName: constraint));
    }

    private static VehicleDbContext Context(string constraint) =>
        new(new DbContextOptionsBuilder<VehicleDbContext>()
            .UseNpgsql("Host=localhost;Database=unused;Username=x;Password=x")
            .AddInterceptors(new UniqueViolation(constraint))
            .Options);

    private static VehicleEntity Vehicle() =>
        VehicleEntity.Create(Guid.NewGuid(), "KA05AB1234", VehicleType.FourWheeler, "Hyundai", "Creta");

    [Test]
    public void LosingTheRace_IsAConflict_WithTheUsualMessage()
    {
        using var db = Context("ix_vehicles_plate_number");

        var ex = Assert.ThrowsAsync<InvalidOperationException>(() => new VehicleRepository(db).AddAsync(Vehicle()))!;

        Assert.That(ex.Message, Does.Contain("is already registered."));
    }

    [Test]
    public void TheIndexName_IsTheOneInTheModel()
    {
        using var db = Context("");

        Assert.That(db.Model.FindEntityType(typeof(VehicleEntity))!.GetIndexes().Where(i => i.IsUnique)
            .Select(i => i.GetDatabaseName()), Does.Contain("ix_vehicles_plate_number"));
    }

    [Test]
    public void AnotherDatabaseError_IsNotHidden()
    {
        using var db = Context("some_other_index");

        Assert.ThrowsAsync<DbUpdateException>(() => new VehicleRepository(db).AddAsync(Vehicle()));
    }
}
