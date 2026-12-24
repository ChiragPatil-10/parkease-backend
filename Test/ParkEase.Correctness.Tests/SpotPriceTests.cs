using ParkEase.Spot.Application.DTOs;
using ParkEase.Spot.Application.Validators;
using ParkEase.Spot.Domain.Entities;
using ParkEase.Spot.Domain.Enums;

namespace ParkEase.Correctness.Tests;

/// <summary>Every spot has a price above 0 (PD-01, BE-011): a free spot could be chosen but never paid for.</summary>
[TestFixture]
public class SpotPriceTests
{
    private static ParkingSpot Spot(decimal price) => ParkingSpot.Create(Guid.NewGuid(), Guid.NewGuid(), "A1", 1,
        SpotType.Standard, VehicleType.FourWheeler, false, false, price);

    [TestCase(0, false)]
    [TestCase(-1, false)]
    [TestCase(0.5, true)]
    public void EveryWayToSetAPrice_FollowsTheSameRule(decimal price, bool allowed)
    {
        var lotId = Guid.NewGuid();
        var item  = new CreateSpotItem("A1", 1, SpotType.Standard, VehicleType.FourWheeler, false, false, price);

        Assert.Multiple(() =>
        {
            Assert.That(new CreateSpotRequestValidator().Validate(new CreateSpotRequest(
                lotId, "A1", 1, SpotType.Standard, VehicleType.FourWheeler, false, false, price)).IsValid, Is.EqualTo(allowed));
            Assert.That(new BulkCreateSpotRequestValidator().Validate(
                new BulkCreateSpotRequest(lotId, [item])).IsValid, Is.EqualTo(allowed));
            Assert.That(new UpdateSpotRequestValidator().Validate(new UpdateSpotRequest(
                SpotType.Standard, VehicleType.FourWheeler, false, false, price, 1)).IsValid, Is.EqualTo(allowed));
            Assert.That(new UpdateSpotPriceRequestValidator().Validate(
                new UpdateSpotPriceRequest(price)).IsValid, Is.EqualTo(allowed));
        });
    }

    [Test]
    public void TheSpotItself_RefusesAPriceOfZero()
    {
        Assert.Throws<ArgumentException>(() => Spot(0m));

        var spot = Spot(20m);
        Assert.Throws<ArgumentException>(() =>
            spot.Update(SpotType.Standard, VehicleType.FourWheeler, false, false, 0m, 1));
        Assert.That(spot.PricePerHour, Is.EqualTo(20m));
    }
}
