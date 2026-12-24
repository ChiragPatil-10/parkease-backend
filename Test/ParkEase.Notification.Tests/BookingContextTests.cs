using ParkEase.Notification.Domain.Entities;

namespace ParkEase.Notification.Tests;

[TestFixture]
public class BookingContextTests
{
    [Test]
    public void Create_StoresContext_AndTruncatesToColumnLengths()
    {
        var map = BookingDriverMap.Create(
            Guid.NewGuid(), Guid.NewGuid(), new string('L', 500), new string('S', 500), 120.5m);

        Assert.That(map.LotName!.Length, Is.EqualTo(200));
        Assert.That(map.SpotNumber!.Length, Is.EqualTo(20));
        Assert.That(map.TotalAmount, Is.EqualTo(120.5m));
    }

    [Test]
    public void Create_WithoutContext_LeavesColumnsNull_AsForRowsCreatedBeforeTheChange()
    {
        var map = BookingDriverMap.Create(Guid.NewGuid(), Guid.NewGuid());

        Assert.That(new object?[] { map.LotName, map.SpotNumber, map.TotalAmount }, Is.All.Null);
    }

    [Test]
    public void Create_BlankNames_BecomeNull()
    {
        var map = BookingDriverMap.Create(Guid.NewGuid(), Guid.NewGuid(), "  ", "");

        Assert.That(map.LotName, Is.Null);
        Assert.That(map.SpotNumber, Is.Null);
    }
}
