using ParkEase.ParkingLot.Application.DTOs;
using ParkEase.ParkingLot.Application.Validators;
using ParkEase.ParkingLot.Domain.Events;

namespace ParkEase.ParkingLot.Tests;

/// <summary>A lot shows the spots that really exist, as reported by the Spot service (PD-06, BE-015).</summary>
[TestFixture]
public class SpotCountsTests
{
    private Harness _h = null!;

    [SetUp]    public void SetUp()    => _h = new Harness();
    [TearDown] public void TearDown() => _h.Dispose();

    [Test]
    public async Task ANewLot_HasNoSpots_WhateverNumberWasTyped()
    {
        var lot = await _h.Service.CreateAsync(Guid.NewGuid(), Harness.NewLotRequest());

        Assert.That((lot.TotalSpots, lot.AvailableSpots), Is.EqualTo((0, 0)));
        Assert.That((await _h.Repo.GetByIdAsync(lot.LotId))!.PlannedSpots, Is.EqualTo(20));
    }

    [Test]
    public async Task ReportedCounts_AreShown_AndAnnouncedOnlyWhenTheyChange()
    {
        var id = (await _h.SeedPendingAsync()).LotId;

        await _h.Service.SetSpotCountsAsync(id, 12, 7);
        await _h.Service.SetSpotCountsAsync(id, 12, 7);

        var lot = await _h.Service.GetByIdAsync(id);
        Assert.Multiple(() =>
        {
            Assert.That((lot.TotalSpots, lot.AvailableSpots), Is.EqualTo((12, 7)));
            Assert.That(_h.Events.Published.OfType<LotAvailabilityUpdatedEvent>().Count(), Is.EqualTo(1));
        });
    }

    [TestCase(-1, 0)]
    [TestCase(3, -1)]
    [TestCase(3, 4)]
    public async Task ImpossibleCounts_AreRefused(int total, int available)
    {
        var id = (await _h.SeedPendingAsync()).LotId;
        Assert.ThrowsAsync<ArgumentException>(() => _h.Service.SetSpotCountsAsync(id, total, available));
    }

    [Test]
    public void AnUnknownLot_IsNotFound() =>
        Assert.ThrowsAsync<KeyNotFoundException>(() => _h.Service.SetSpotCountsAsync(Guid.NewGuid(), 1, 1));

    [Test]
    public async Task EditingALot_KeepsTheRealCounts()
    {
        var owner = Guid.NewGuid();
        var id    = (await _h.SeedPendingAsync(owner)).LotId;

        var lot = await _h.Service.UpdateAsync(id, owner, Harness.NewUpdate() with { TotalSpots = 500 });

        Assert.That((lot.TotalSpots, lot.AvailableSpots), Is.EqualTo((10, 10)));
    }

    [Test]
    public void TheNumberOfSpots_IsOptional_ButNotZero()
    {
        var create = new CreateLotRequestValidator();
        var update = new UpdateLotRequestValidator();
        Assert.Multiple(() =>
        {
            Assert.That(create.Validate(Harness.NewLotRequest() with { TotalSpots = null }).IsValid, Is.True);
            Assert.That(update.Validate(Harness.NewUpdate() with { TotalSpots = null }).IsValid, Is.True);
            Assert.That(create.Validate(Harness.NewLotRequest() with { TotalSpots = 0 }).IsValid, Is.False);
            Assert.That(update.Validate(Harness.NewUpdate() with { TotalSpots = 0 }).IsValid, Is.False);
        });
    }

    [Test]
    public void ARequestWithoutTheField_IsAccepted()
    {
        var request = System.Text.Json.JsonSerializer.Deserialize<CreateLotRequest>(
            """{"name":"A","address":"B","city":"C","minPricePerHour":1,"maxPricePerHour":2,"openTime":"06:00:00","closeTime":"22:00:00"}""",
            new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web))!;

        Assert.That(request.TotalSpots, Is.Null);
    }
}
