extern alias SpotInfra;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;
using ParkEase.Spot.Domain.Entities;
using ParkEase.Spot.Domain.Enums;
using SpotInfra::ParkEase.Spot.Infrastructure.Data;
using SpotInfra::ParkEase.Spot.Infrastructure.Data.Repositories;

namespace ParkEase.Correctness.Tests;

/// <summary>A duplicate spot number is a conflict (409), not a server error (BE-013).</summary>
[TestFixture]
public class DuplicateSpotNumberTests
{
    /// <summary>Fails the save the way Npgsql reports a unique violation, before any connection is opened.</summary>
    private sealed class UniqueViolation(string constraint) : SaveChangesInterceptor
    {
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken ct = default)
            => throw new DbUpdateException("save failed", new PostgresException(
                "duplicate key", "ERROR", "ERROR", PostgresErrorCodes.UniqueViolation, constraintName: constraint));
    }

    private static SpotDbContext Context(string constraint) =>
        new(new DbContextOptionsBuilder<SpotDbContext>()
            .UseNpgsql("Host=localhost;Database=unused;Username=x;Password=x")
            .AddInterceptors(new UniqueViolation(constraint))
            .Options);

    private static ParkingSpot Spot() => ParkingSpot.Create(Guid.NewGuid(), Guid.NewGuid(), "A1", 1,
        SpotType.Standard, VehicleType.FourWheeler, false, false, 20m);

    [Test]
    public void ADuplicateNumber_IsAConflict_SingleAndBulk()
    {
        using var db = Context("ix_spots_lot_id_spot_number");
        var repo = new SpotRepository(db);

        Assert.ThrowsAsync<InvalidOperationException>(() => repo.AddAsync(Spot()));
        Assert.ThrowsAsync<InvalidOperationException>(() => repo.AddRangeAsync([Spot(), Spot()]));
    }

    [Test]
    public void TheIndexName_IsTheOneInTheModel()
    {
        using var db = Context("");

        Assert.That(db.Model.FindEntityType(typeof(ParkingSpot))!.GetIndexes().Where(i => i.IsUnique)
            .Select(i => i.GetDatabaseName()), Does.Contain("ix_spots_lot_id_spot_number"));
    }

    [Test]
    public void AnotherDatabaseError_IsNotHidden()
    {
        using var db = Context("some_other_index");

        Assert.ThrowsAsync<DbUpdateException>(() => new SpotRepository(db).AddAsync(Spot()));
    }
}
