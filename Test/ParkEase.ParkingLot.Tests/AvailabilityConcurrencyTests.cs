using Microsoft.EntityFrameworkCore;
using ParkEase.ParkingLot.Domain.Entities;
using ParkEase.ParkingLot.Infrastructure.Data.Repositories;

namespace ParkEase.ParkingLot.Tests;

/// <summary>
/// The available-spot counter must survive a manager edit or another counter change that lands between the read
/// and the save (BE-010). Runs on PostgreSQL because the in-memory provider has no xmin.
/// </summary>
[TestFixture]
public class AvailabilityConcurrencyTests
{
    private static async Task<Guid> SeedAsync(string cs)
    {
        await using var ctx = TempPostgres.Context(cs);
        var lot = ParkingLotEntity.Create("Lot", "123 MG Road, Bangalore", "Bangalore", 12.97, 77.59,
            10, 10m, 20m, new TimeOnly(6, 0), new TimeOnly(22, 0), Guid.NewGuid());
        lot.SetSpotCounts(10, 10);
        await new ParkingLotRepository(ctx).AddAsync(lot);
        return lot.LotId;
    }

    private static async Task ModifyAsync(string cs, Guid id, Action<ParkingLotEntity> change)
    {
        await using var ctx = TempPostgres.Context(cs);
        await new ParkingLotRepository(ctx).ModifyAsync(id, change);
    }

    private static async Task<ParkingLotEntity> ReadAsync(string cs, Guid id)
    {
        await using var ctx = TempPostgres.Context(cs);
        return await ctx.ParkingLots.AsNoTracking().SingleAsync(l => l.LotId == id);
    }

    [Test]
    public Task AManagerEdit_DoesNotOverwriteABookingThatLandsInBetween() => TempPostgres.RunAsync(async cs =>
    {
        var id = await SeedAsync(cs);
        var attempts = 0;

        await ModifyAsync(cs, id, lot =>
        {
            // After the edit has read the lot and before it saves, a booking takes a spot.
            if (++attempts == 1)
                ModifyAsync(cs, id, l => l.SetSpotCounts(10, 9)).GetAwaiter().GetResult();

            lot.Update("Renamed", lot.Address, lot.City, lot.Latitude, lot.Longitude, 12, 10m, 20m,
                lot.OpenTime, lot.CloseTime, null);
        });

        var saved = await ReadAsync(cs, id);
        Assert.Multiple(() =>
        {
            Assert.That(attempts, Is.EqualTo(2), "the stale save must be refused and retried");
            Assert.That(saved.Name, Is.EqualTo("Renamed"));
            Assert.That(saved.AvailableSpots, Is.EqualTo(9), "the booking is still counted");
            Assert.That(saved.TotalSpots, Is.EqualTo(10), "the typed number does not change the real count");
            Assert.That(saved.PlannedSpots, Is.EqualTo(12));
        });
    });

    [Test]
    public Task ParallelReservations_AreAllCounted() => TempPostgres.RunAsync(async cs =>
    {
        var id = await SeedAsync(cs);

        await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => ModifyAsync(cs, id, l => l.DecrementAvailable())));

        Assert.That((await ReadAsync(cs, id)).AvailableSpots, Is.EqualTo(6));
    });

    [Test]
    public Task Modify_OfAMissingLot_ReturnsNull() => TempPostgres.RunAsync(async cs =>
    {
        await using var ctx = TempPostgres.Context(cs);
        Assert.That(await new ParkingLotRepository(ctx).ModifyAsync(Guid.NewGuid(), _ => { }), Is.Null);
    });
}
