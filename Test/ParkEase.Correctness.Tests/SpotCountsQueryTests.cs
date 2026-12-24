extern alias SpotInfra;

using Microsoft.EntityFrameworkCore;
using Npgsql;
using ParkEase.Spot.Domain.Entities;
using ParkEase.Spot.Domain.Enums;
using ParkEase.Spot.Domain.Interfaces;
using SpotInfra::ParkEase.Spot.Infrastructure.Data;
using SpotInfra::ParkEase.Spot.Infrastructure.Data.Repositories;

namespace ParkEase.Correctness.Tests;

/// <summary>The counting query on real PostgreSQL. Needs PARKEASE_TEST_POSTGRES; uses and drops its own database.</summary>
[TestFixture]
public class SpotCountsQueryTests
{
    [Test]
    public async Task Counts_AreTheTotalAndTheFreeSpots_PerLot()
    {
        var admin = Environment.GetEnvironmentVariable("PARKEASE_TEST_POSTGRES");
        if (string.IsNullOrWhiteSpace(admin))
            Assert.Ignore("Set PARKEASE_TEST_POSTGRES to run this test against a real PostgreSQL server.");

        var cs = new NpgsqlConnectionStringBuilder(admin)
            { Database = "parkease_migtest_" + Guid.NewGuid().ToString("N")[..12], Pooling = false }.ConnectionString;
        await using var db = new SpotDbContext(new DbContextOptionsBuilder<SpotDbContext>()
            .UseNpgsql(cs, o => o.MigrationsAssembly(typeof(SpotDbContext).Assembly.FullName)).Options);
        await db.Database.MigrateAsync();
        try
        {
            var (lotA, lotB) = (Guid.NewGuid(), Guid.NewGuid());
            var taken = Spot(lotA, "A3");
            taken.Reserve(Guid.NewGuid());
            var repo = new SpotRepository(db);
            await repo.AddRangeAsync(new[] { Spot(lotA, "A1"), Spot(lotA, "A2"), taken, Spot(lotB, "B1") });

            Assert.That(await repo.GetCountsAsync(lotA), Is.EqualTo(new SpotCounts(3, 2)));
            Assert.That(await repo.GetCountsAsync(lotB), Is.EqualTo(new SpotCounts(1, 1)));
            Assert.That(await repo.GetCountsAsync(Guid.NewGuid()), Is.EqualTo(new SpotCounts(0, 0)));
            Assert.That(await repo.GetLotIdsAsync(), Is.EquivalentTo(new[] { lotA, lotB }));
        }
        finally
        {
            await db.Database.EnsureDeletedAsync(); // only the database created above
        }
    }

    private static ParkingSpot Spot(Guid lotId, string number) => ParkingSpot.Create(
        lotId, Guid.NewGuid(), number, 1, SpotType.Standard, VehicleType.FourWheeler, false, false, 20m);
}
