using Microsoft.EntityFrameworkCore;
using ParkEase.ParkingLot.Application.Exceptions;
using ParkEase.ParkingLot.Application.Services;

namespace ParkEase.ParkingLot.Tests;

/// <summary>A lot with active bookings cannot be deleted; a deleted lot is hidden, not erased (PD-05, BE-012).</summary>
[TestFixture]
public class DeleteLotTests
{
    private readonly Guid _owner = Guid.NewGuid();
    private Harness _h = null!;
    private Guid _lotId;

    [SetUp]
    public async Task SetUp()
    {
        _h = new Harness();
        _lotId = (await _h.SeedPendingAsync(_owner)).LotId;
        await _h.Service.ApproveAsync(_lotId, new(null));
        await _h.Service.ToggleOpenAsync(_lotId, _owner);
    }

    [TearDown] public void TearDown() => _h.Dispose();

    private async Task AssertStillThere() => Assert.That((await _h.Service.GetByIdAsync(_lotId)).IsOpen, Is.True);

    [Test]
    public async Task WithAnActiveBooking_IsRefused_AlsoForAnAdmin()
    {
        _h.Bookings.Active = 1;

        foreach (var isAdmin in new[] { false, true })
        {
            var ex = Assert.ThrowsAsync<InvalidOperationException>(() => _h.Service.DeleteAsync(_lotId, _owner, isAdmin))!;
            Assert.That(ex.Message, Is.EqualTo(ParkingLotService.HasActiveBookingsMessage));
        }
        await AssertStillThere();
    }

    [Test]
    public async Task WhenBookingCannotBeAsked_NothingIsDeleted()
    {
        _h.Bookings.Failure = new TimeoutException();

        Assert.ThrowsAsync<ServiceUnavailableException>(() => _h.Service.DeleteAsync(_lotId, _owner, false));
        await AssertStillThere();
    }

    [Test]
    public async Task SomeoneElsesLot_IsForbidden()
    {
        Assert.ThrowsAsync<NotOwnerException>(() => _h.Service.DeleteAsync(_lotId, Guid.NewGuid(), false));
        await AssertStillThere();
    }

    [Test]
    public async Task ADeletedLot_IsHiddenEverywhere_ButItsRowIsKept()
    {
        await _h.Service.DeleteAsync(_lotId, _owner, false);

        Assert.ThrowsAsync<KeyNotFoundException>(() => _h.Service.GetByIdAsync(_lotId));
        Assert.That(await _h.Service.GetByManagerAsync(_owner), Is.Empty);
        Assert.That((await _h.Service.GetAllAsync(1, 10)).TotalCount, Is.Zero);
        Assert.That((await _h.Service.SearchByCityAsync(new("Bangalore", null, null, 1, 10))).TotalCount, Is.Zero);
        Assert.That(await _h.Service.SearchNearbyAsync(new(12.97, 77.59, 5, null, null)), Is.Empty);

        var row = await _h.Db.ParkingLots.IgnoreQueryFilters().SingleAsync(l => l.LotId == _lotId);
        Assert.That(row.ArchivedAt, Is.Not.Null);
        Assert.That(row.IsOpen, Is.False);
    }

    [Test]
    public async Task DeletingTwice_IsNotFound()
    {
        await _h.Service.DeleteAsync(_lotId, _owner, false);
        Assert.ThrowsAsync<KeyNotFoundException>(() => _h.Service.DeleteAsync(_lotId, _owner, false));
    }
}
