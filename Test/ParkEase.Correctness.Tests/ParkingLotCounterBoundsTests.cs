using ParkEase.ParkingLot.Domain.Entities;

namespace ParkEase.Correctness.Tests;

/// <summary>The lot counter itself is guarded: it can never leave [0, TotalSpots].</summary>
[TestFixture]
public class ParkingLotCounterBoundsTests
{
    private static ParkingLotEntity NewLot(int totalSpots)
    {
        var lot = ParkingLotEntity.Create("Lot", "1 Main St", "Pune", 18.5, 73.8, totalSpots,
            10m, 50m, new TimeOnly(6, 0), new TimeOnly(22, 0), Guid.NewGuid());
        lot.SetSpotCounts(totalSpots, totalSpots);
        return lot;
    }

    [Test]
    public void Decrement_NeverGoesBelowZero()
    {
        var lot = NewLot(2);
        lot.DecrementAvailable();
        lot.DecrementAvailable();

        Assert.Throws<InvalidOperationException>(() => lot.DecrementAvailable());
        Assert.That(lot.AvailableSpots, Is.EqualTo(0));
    }

    [Test]
    public void Increment_NeverExceedsTotalSpots()
    {
        var lot = NewLot(2);

        Assert.Throws<InvalidOperationException>(() => lot.IncrementAvailable());
        Assert.That(lot.AvailableSpots, Is.EqualTo(2));
    }
}
