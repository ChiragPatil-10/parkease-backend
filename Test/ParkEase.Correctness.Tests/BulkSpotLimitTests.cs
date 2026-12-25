using ParkEase.Spot.Application.DTOs;
using ParkEase.Spot.Application.Validators;
using ParkEase.Spot.Domain.Enums;

namespace ParkEase.Correctness.Tests;

[TestFixture]
public class BulkSpotLimitTests
{
    [TestCase(200, true)]
    [TestCase(201, false)]
    public void AtMost200Spots_AtOnce(int count, bool valid)
    {
        var spots = Enumerable.Range(1, count).Select(i => new CreateSpotItem($"A-{i}", 0, SpotType.Compact, VehicleType.FourWheeler, false, false, 20m)).ToList();

        var result = new BulkCreateSpotRequestValidator().Validate(new BulkCreateSpotRequest(Guid.NewGuid(), spots));

        Assert.That(result.IsValid, Is.EqualTo(valid));
    }
}
