using ParkEase.ParkingLot.Application.Services;
using ParkEase.ParkingLot.Application.Validators;
using ParkEase.ParkingLot.Domain.Entities;

namespace ParkEase.ParkingLot.Tests;

/// <summary>What a manager may type for a lot: hours (PD-04, BE-024), price (PD-01) and address (PD-12, BE-022).</summary>
[TestFixture]
public class LotInputRulesTests
{
    [TestCase("06:00", "22:00", true)]
    [TestCase("18:00", "06:00", true)]  // overnight
    [TestCase("00:00", "23:59", true)]  // never closes
    [TestCase("09:00", "09:00", false)]
    public void Hours_AllowOvernight_AndRefuseEqualTimes(string open, string close, bool allowed)
    {
        var (o, c) = (TimeOnly.Parse(open), TimeOnly.Parse(close));
        var create = new CreateLotRequestValidator().Validate(Harness.NewLotRequest() with { OpenTime = o, CloseTime = c });
        var update = new UpdateLotRequestValidator().Validate(Harness.NewUpdate() with { OpenTime = o, CloseTime = c });

        Assert.Multiple(() =>
        {
            Assert.That(create.IsValid, Is.EqualTo(allowed));
            Assert.That(update.IsValid, Is.EqualTo(allowed));
        });
        if (!allowed)
            Assert.That(create.Errors.Single().ErrorMessage, Is.EqualTo(ParkingLotEntity.SameTimesMessage));
    }

    [Test]
    public void AMinimumPriceOfZero_IsRefused()
    {
        Assert.Multiple(() =>
        {
            Assert.That(new CreateLotRequestValidator().Validate(Harness.NewLotRequest() with { MinPricePerHour = 0m }).IsValid, Is.False);
            Assert.That(new UpdateLotRequestValidator().Validate(Harness.NewUpdate() with { MinPricePerHour = 0m }).IsValid, Is.False);
        });
    }

    [Test]
    public async Task AnAddressTheMapDoesNotKnow_IsBadInput_AndNothingIsSaved()
    {
        using var h = new Harness();
        var manager = Guid.NewGuid();
        var lot = await h.Service.CreateAsync(manager, Harness.NewLotRequest());
        h.Geocoder.Finds = false;

        // ArgumentException is HTTP 400.
        var onCreate = Assert.ThrowsAsync<ArgumentException>(() => h.Service.CreateAsync(manager, Harness.NewLotRequest("Second")));
        var onUpdate = Assert.ThrowsAsync<ArgumentException>(() => h.Service.UpdateAsync(lot.LotId, manager,
            Harness.NewUpdate() with { Address = "Nowhere Street 999, Atlantis" }));

        Assert.Multiple(() =>
        {
            Assert.That(onCreate!.Message, Is.EqualTo(ParkingLotService.AddressNotFoundMessage));
            Assert.That(onUpdate!.Message, Is.EqualTo(ParkingLotService.AddressNotFoundMessage));
            Assert.That(h.Db.ParkingLots.Count(), Is.EqualTo(1));
        });
    }
}
