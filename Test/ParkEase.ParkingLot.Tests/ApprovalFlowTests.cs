using ParkEase.ParkingLot.Application.DTOs;
using ParkEase.ParkingLot.Domain.Entities;
using ParkEase.ParkingLot.Domain.Enums;
using ParkEase.ParkingLot.Domain.Events;

namespace ParkEase.ParkingLot.Tests;

[TestFixture]
public class ApprovalFlowTests
{
    private Harness _h = null!;

    [SetUp] public void SetUp() => _h = new Harness();
    [TearDown] public void TearDown() => _h.Dispose();

    // ── create (unchanged behaviour) ─────────────────────────────────────────

    [Test]
    public async Task Create_StillAutoApproves_AndPublishesLotApproved()
    {
        var manager = Guid.NewGuid();

        var lot = await _h.Service.CreateAsync(manager, Harness.NewLotRequest());

        Assert.Multiple(() =>
        {
            Assert.That(lot.ApprovalStatus, Is.EqualTo("Approved"));
            Assert.That(lot.IsApproved, Is.True);
            Assert.That(lot.ApprovalFeedback, Is.EqualTo("Auto-approved: manager account is verified."));
            Assert.That(lot.ApprovedAt, Is.Not.Null);
            Assert.That(lot.ManagerName, Is.Null);
        });

        var published = _h.Events.Published.OfType<LotApprovedEvent>().Single();
        Assert.That(published.LotId, Is.EqualTo(lot.LotId));
        Assert.That(published.ManagerId, Is.EqualTo(manager));
        Assert.That(published.LotName, Is.EqualTo("Central Lot"));
        Assert.That(_h.Events.Published.OfType<LotRejectedEvent>(), Is.Empty);
    }

    [Test]
    public async Task Create_PersistsApprovedStateInTheDatabase()
    {
        var created = await _h.Service.CreateAsync(Guid.NewGuid(), Harness.NewLotRequest());

        var stored = await _h.Repo.GetByIdAsync(created.LotId);

        Assert.That(stored!.ApprovalStatus, Is.EqualTo(ApprovalStatus.Approved));
        Assert.That(stored.IsApproved, Is.True);
    }

    [Test]
    public void NewEntity_StartsPendingAndNotApproved()
    {
        var lot = NewEntity();

        Assert.Multiple(() =>
        {
            Assert.That(lot.ApprovalStatus, Is.EqualTo(ApprovalStatus.Pending));
            Assert.That(lot.IsApproved, Is.False);
            Assert.That(lot.RejectedAt, Is.Null);
        });
    }

    // ── approve ──────────────────────────────────────────────────────────────

    [Test]
    public async Task Approve_FromPending_ApprovesAndPublishes()
    {
        var lot = await _h.SeedPendingAsync();

        var result = await _h.Service.ApproveAsync(lot.LotId, new ApproveLotRequest("  Looks good  "));

        Assert.Multiple(() =>
        {
            Assert.That(result.ApprovalStatus, Is.EqualTo("Approved"));
            Assert.That(result.IsApproved, Is.True);
            Assert.That(result.ApprovalFeedback, Is.EqualTo("Looks good"));
        });
        var evt = _h.Events.Published.OfType<LotApprovedEvent>().Single();
        Assert.That(evt.LotId, Is.EqualTo(lot.LotId));
        Assert.That(evt.ManagerId, Is.EqualTo(lot.ManagerId));
    }

    [Test]
    public async Task Approve_AlreadyApproved_IsA409AndPublishesNothing()
    {
        var created = await _h.Service.CreateAsync(Guid.NewGuid(), Harness.NewLotRequest());
        _h.Events.Published.Clear();

        var ex = Assert.ThrowsAsync<InvalidOperationException>(
            () => _h.Service.ApproveAsync(created.LotId, new ApproveLotRequest()));

        Assert.That(ex!.Message, Is.EqualTo("Lot is not pending approval."));
        Assert.That(_h.Events.Published, Is.Empty);
    }

    [Test]
    public async Task Approve_Rejected_IsA409()
    {
        var lot = await _h.SeedPendingAsync();
        await _h.Service.RejectAsync(lot.LotId, new RejectLotRequest("no"));
        _h.Events.Published.Clear();

        var ex = Assert.ThrowsAsync<InvalidOperationException>(
            () => _h.Service.ApproveAsync(lot.LotId, new ApproveLotRequest()));

        Assert.That(ex!.Message, Is.EqualTo("Lot is not pending approval."));
        Assert.That(_h.Events.Published, Is.Empty);
    }

    [Test]
    public void Approve_UnknownLot_IsNotFound()
        => Assert.ThrowsAsync<KeyNotFoundException>(
            () => _h.Service.ApproveAsync(Guid.NewGuid(), new ApproveLotRequest()));

    // ── reject ───────────────────────────────────────────────────────────────

    [Test]
    public async Task Reject_FromPending_SetsFieldsAndPublishes()
    {
        var lot = await _h.SeedPendingAsync(name: "Needs Work");

        var result = await _h.Service.RejectAsync(lot.LotId, new RejectLotRequest("Photos missing"));

        var stored = (await _h.Repo.GetByIdAsync(lot.LotId))!;
        Assert.Multiple(() =>
        {
            Assert.That(result.ApprovalStatus, Is.EqualTo("Rejected"));
            Assert.That(result.IsApproved, Is.False);
            Assert.That(result.IsOpen, Is.False);
            Assert.That(result.ApprovalFeedback, Is.EqualTo("Photos missing"));
            Assert.That(stored.ApprovalStatus, Is.EqualTo(ApprovalStatus.Rejected));
            Assert.That(stored.RejectedAt, Is.Not.Null);
            Assert.That(stored.IsApproved, Is.False);
            Assert.That(stored.IsOpen, Is.False);
        });

        var evt = _h.Events.Published.OfType<LotRejectedEvent>().Single();
        Assert.Multiple(() =>
        {
            Assert.That(evt.LotId, Is.EqualTo(lot.LotId));
            Assert.That(evt.ManagerId, Is.EqualTo(lot.ManagerId));
            Assert.That(evt.LotName, Is.EqualTo("Needs Work"));
            Assert.That(evt.Feedback, Is.EqualTo("Photos missing"));
        });
        Assert.That(_h.Events.Published.OfType<LotApprovedEvent>(), Is.Empty);
    }

    [Test]
    public async Task Reject_OfAnApprovedOpenLot_IsRefused_AndLeavesItOpen()
    {
        var created = await _h.Service.CreateAsync(Guid.NewGuid(), Harness.NewLotRequest());
        await _h.Service.ToggleOpenAsync(created.LotId, created.ManagerId);

        Assert.ThrowsAsync<InvalidOperationException>(
            () => _h.Service.RejectAsync(created.LotId, new RejectLotRequest()));

        var stored = (await _h.Repo.GetByIdAsync(created.LotId))!;
        Assert.That(stored.IsOpen, Is.True);
        Assert.That(stored.ApprovalStatus, Is.EqualTo(ApprovalStatus.Approved));
    }

    [TestCase(null, null)]
    [TestCase("", null)]
    [TestCase("   ", null)]
    [TestCase("  too small  ", "too small")]
    public async Task Reject_TrimsFeedback_AndEmptyBecomesNull(string? input, string? expected)
    {
        var lot = await _h.SeedPendingAsync();

        var result = await _h.Service.RejectAsync(lot.LotId, new RejectLotRequest(input));

        Assert.That(result.ApprovalFeedback, Is.EqualTo(expected));
        Assert.That(_h.Events.Published.OfType<LotRejectedEvent>().Single().Feedback, Is.EqualTo(expected));
    }

    [Test]
    public async Task Reject_Exactly500Characters_IsAccepted()
    {
        var lot = await _h.SeedPendingAsync();
        var text = new string('x', 500);

        var result = await _h.Service.RejectAsync(lot.LotId, new RejectLotRequest("  " + text + "  "));

        Assert.That(result.ApprovalFeedback, Is.EqualTo(text));
    }

    [Test]
    public async Task Reject_Over500Characters_IsABadRequest_AndChangesNothing()
    {
        var lot = await _h.SeedPendingAsync();

        Assert.ThrowsAsync<ArgumentException>(
            () => _h.Service.RejectAsync(lot.LotId, new RejectLotRequest(new string('x', 501))));

        var stored = (await _h.Repo.GetByIdAsync(lot.LotId))!;
        Assert.That(stored.ApprovalStatus, Is.EqualTo(ApprovalStatus.Pending));
        Assert.That(_h.Events.Published, Is.Empty);
    }

    [Test]
    public async Task Reject_AlreadyRejectedOrApproved_IsA409()
    {
        var rejected = await _h.SeedPendingAsync();
        await _h.Service.RejectAsync(rejected.LotId, new RejectLotRequest());
        var approved = await _h.Service.CreateAsync(Guid.NewGuid(), Harness.NewLotRequest());
        _h.Events.Published.Clear();

        foreach (var id in new[] { rejected.LotId, approved.LotId })
        {
            var ex = Assert.ThrowsAsync<InvalidOperationException>(
                () => _h.Service.RejectAsync(id, new RejectLotRequest("again")));
            Assert.That(ex!.Message, Is.EqualTo("Lot is not pending approval."));
        }

        Assert.That(_h.Events.Published, Is.Empty);
    }

    [Test]
    public void Reject_UnknownLot_IsNotFound()
        => Assert.ThrowsAsync<KeyNotFoundException>(
            () => _h.Service.RejectAsync(Guid.NewGuid(), new RejectLotRequest()));

    // ── manager edits ────────────────────────────────────────────────────────

    [Test]
    public async Task EditingARejectedLot_ReturnsItToPending_WithoutAutoApproving()
    {
        var lot = await _h.SeedPendingAsync();
        await _h.Service.RejectAsync(lot.LotId, new RejectLotRequest("Fix the address"));
        _h.Events.Published.Clear();

        var result = await _h.Service.UpdateAsync(lot.LotId, lot.ManagerId, Harness.NewUpdate());

        var stored = (await _h.Repo.GetByIdAsync(lot.LotId))!;
        Assert.Multiple(() =>
        {
            Assert.That(result.ApprovalStatus, Is.EqualTo("Pending"));
            Assert.That(result.IsApproved, Is.False);
            Assert.That(stored.ApprovalStatus, Is.EqualTo(ApprovalStatus.Pending));
            Assert.That(stored.RejectedAt, Is.Null);
            Assert.That(stored.IsOpen, Is.False);
            Assert.That(stored.ApprovalFeedback, Is.EqualTo("Fix the address"), "feedback kept until the next decision");
            Assert.That(_h.Events.Published, Is.Empty, "no auto-approval, no event");
        });
    }

    [Test]
    public async Task ResubmittedLot_CanBeApprovedAgain()
    {
        var lot = await _h.SeedPendingAsync();
        await _h.Service.RejectAsync(lot.LotId, new RejectLotRequest("Fix"));
        await _h.Service.UpdateAsync(lot.LotId, lot.ManagerId, Harness.NewUpdate());

        var result = await _h.Service.ApproveAsync(lot.LotId, new ApproveLotRequest("OK now"));

        Assert.That(result.ApprovalStatus, Is.EqualTo("Approved"));
        Assert.That(result.IsApproved, Is.True);
        Assert.That(result.ApprovalFeedback, Is.EqualTo("OK now"));
    }

    [Test]
    public async Task EditingAPendingLot_KeepsItPending()
    {
        var lot = await _h.SeedPendingAsync();

        var result = await _h.Service.UpdateAsync(lot.LotId, lot.ManagerId, Harness.NewUpdate());

        Assert.That(result.ApprovalStatus, Is.EqualTo("Pending"));
        Assert.That(result.IsApproved, Is.False);
        Assert.That(_h.Events.Published, Is.Empty);
    }

    [Test]
    public async Task EditingAnApprovedLot_KeepsItApproved()
    {
        var created = await _h.Service.CreateAsync(Guid.NewGuid(), Harness.NewLotRequest());
        _h.Events.Published.Clear();

        var result = await _h.Service.UpdateAsync(created.LotId, created.ManagerId, Harness.NewUpdate());

        Assert.That(result.ApprovalStatus, Is.EqualTo("Approved"));
        Assert.That(result.IsApproved, Is.True);
        Assert.That(result.ApprovalFeedback, Is.EqualTo("Auto-approved: manager account is verified."));
        Assert.That(_h.Events.Published, Is.Empty);
    }

    // ── IsApproved is true only for Approved ─────────────────────────────────

    [Test]
    public async Task IsApproved_IsTrueOnlyWhenApprovalStatusIsApproved()
    {
        await _h.SeedPendingAsync(name: "Pending");
        var rejected = await _h.SeedPendingAsync(name: "Rejected");
        await _h.Service.RejectAsync(rejected.LotId, new RejectLotRequest());
        await _h.Service.CreateAsync(Guid.NewGuid(), Harness.NewLotRequest("Approved"));
        var resubmitted = await _h.SeedPendingAsync(name: "Resubmitted");
        await _h.Service.RejectAsync(resubmitted.LotId, new RejectLotRequest());
        await _h.Service.UpdateAsync(resubmitted.LotId, resubmitted.ManagerId, Harness.NewUpdate("Resubmitted"));

        var all = _h.Db.ParkingLots.ToList();
        Assert.That(all, Has.Count.EqualTo(4));
        foreach (var lot in all)
            Assert.That(lot.IsApproved, Is.EqualTo(lot.ApprovalStatus == ApprovalStatus.Approved),
                $"{lot.Name}: {lot.ApprovalStatus}");

        Assert.That(all.Count(l => l.IsApproved), Is.EqualTo(1));
    }

    [Test]
    public async Task DriverSearch_ReturnsOnlyApprovedLots()
    {
        var rejected = await _h.SeedPendingAsync(name: "Rejected");
        await _h.Service.RejectAsync(rejected.LotId, new RejectLotRequest());
        await _h.SeedPendingAsync(name: "Pending");
        await _h.Service.CreateAsync(Guid.NewGuid(), Harness.NewLotRequest("Approved"));

        var result = await _h.Service.SearchByCityAsync(new SearchLotsRequest("bangalore"));

        Assert.That(result.Items.Select(i => i.Name), Is.EqualTo(new[] { "Approved" }));
    }

    [Test]
    public void ToggleOpen_OnPendingOrRejectedLot_StillRefuses()
    {
        var lot = NewEntity();
        Assert.Throws<InvalidOperationException>(lot.ToggleOpen);

        lot.Reject("x");
        Assert.Throws<InvalidOperationException>(lot.ToggleOpen);
    }

    private static ParkingLotEntity NewEntity() => ParkingLotEntity.Create(
        "Lot", "123 MG Road", "Bangalore", 1, 1, 5, 1m, 2m, new TimeOnly(6, 0), new TimeOnly(22, 0), Guid.NewGuid());
}
