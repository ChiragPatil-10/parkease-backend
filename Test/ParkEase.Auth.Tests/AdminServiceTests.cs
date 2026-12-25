using Moq;
using ParkEase.Auth.Application.Interface;
using ParkEase.Auth.Application.Services;
using ParkEase.Auth.Domain.Entities;
using ParkEase.Auth.Domain.Enums;
using ParkEase.Auth.Domain.Events;
using ParkEase.Auth.Domain.Interface;

namespace ParkEase.Auth.Tests.Unit;

[TestFixture]
public class AdminServiceTests
{
    private sealed class RecordingEvents : IEventPublisher
    {
        public List<IDomainEvent> Published { get; } = new();
        public Task PublishAsync<T>(T domainEvent, CancellationToken ct = default) where T : IDomainEvent
        {
            Published.Add(domainEvent);
            return Task.CompletedTask;
        }
    }

    private Mock<IUserRepository> _users = null!;
    private Mock<IAuditLogRepository> _audit = null!;
    private Mock<IManagerApplicationRepository> _apps = null!;
    private Mock<IRefreshTokenRepository> _tokens = null!;
    private RecordingEvents _events = null!;
    private List<AuditLog> _auditRows = null!;
    private AdminService _sut = null!;

    private static readonly Guid AdminActor = Guid.NewGuid();

    [SetUp]
    public void SetUp()
    {
        _users  = new Mock<IUserRepository>();
        _audit  = new Mock<IAuditLogRepository>();
        _apps   = new Mock<IManagerApplicationRepository>();
        _tokens = new Mock<IRefreshTokenRepository>();
        _events = new RecordingEvents();
        _auditRows = new List<AuditLog>();

        _audit.Setup(a => a.AddAsync(It.IsAny<AuditLog>(), It.IsAny<CancellationToken>()))
              .Callback((AuditLog l, CancellationToken _) => _auditRows.Add(l))
              .Returns(Task.CompletedTask);
        _apps.Setup(a => a.GetLatestStatusByUserIdsAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
             .ReturnsAsync(new Dictionary<Guid, ApplicationStatus>());

        _sut = new AdminService(_users.Object, _audit.Object, _apps.Object, _tokens.Object, _events, new NoTransaction());
    }

    // ── fixtures ─────────────────────────────────────────────────────────────

    private static User Driver(bool active = true)
    {
        var u = User.Create("Dee Driver", $"d{Guid.NewGuid():N}@example.test", "hash", UserRole.Driver);
        if (!active) u.Deactivate();
        return u;
    }

    private static User Admin(bool active = true)
    {
        var u = User.Create("Ada Admin", $"a{Guid.NewGuid():N}@example.test", "hash", UserRole.Admin);
        if (!active) u.Deactivate();
        return u;
    }

    private static User ActiveManager()
        => User.Create("Max Manager", $"m{Guid.NewGuid():N}@example.test", "hash", UserRole.Manager);

    private static User InactiveManager()
        => User.CreatePendingManager("Max Manager", $"m{Guid.NewGuid():N}@example.test", "hash");

    private void Exists(User u)
        => _users.Setup(r => r.GetByIdAsync(u.UserId, It.IsAny<CancellationToken>())).ReturnsAsync(u);

    private void LatestApplication(params (User User, ApplicationStatus Status)[] rows)
    {
        var map = rows.ToDictionary(r => r.User.UserId, r => r.Status);
        _apps.Setup(a => a.GetLatestStatusByUserIdsAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
             .ReturnsAsync((IReadOnlyCollection<Guid> ids, CancellationToken _) =>
                 map.Where(kv => ids.Contains(kv.Key)).ToDictionary(kv => kv.Key, kv => kv.Value));
    }

    private void Page(params User[] users)
        => _users.Setup(r => r.GetAllAsync(It.IsAny<UserRole?>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
                 .ReturnsAsync((users.AsEnumerable(), users.Length));

    private void AssertNothingChanged()
    {
        _users.Verify(r => r.UpdateAsync(It.IsAny<User>(), It.IsAny<CancellationToken>()), Times.Never);
        _tokens.Verify(t => t.RevokeAllActiveForUserAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
        Assert.That(_auditRows, Is.Empty);
        Assert.That(_events.Published, Is.Empty);
    }

    // ── Status ───────────────────────────────────────────────────────────────

    [Test]
    public async Task List_GivesEveryStatus()
    {
        var active      = Driver();
        var pending     = InactiveManager();
        var rejected    = InactiveManager();
        var suspDriver  = Driver(active: false);
        var suspManager = InactiveManager();   // approved earlier, then suspended
        var noAppMgr    = InactiveManager();   // inactive manager with no application at all
        Page(active, pending, rejected, suspDriver, suspManager, noAppMgr);
        LatestApplication((pending, ApplicationStatus.Pending), (rejected, ApplicationStatus.Rejected),
                          (suspManager, ApplicationStatus.Approved));

        var rows = (await _sut.GetAllUsersAsync(null, 1, 10)).Items.ToDictionary(r => r.UserId);

        Assert.Multiple(() =>
        {
            Assert.That(rows[active.UserId].Status,      Is.EqualTo("Active"));
            Assert.That(rows[pending.UserId].Status,     Is.EqualTo("PendingApproval"));
            Assert.That(rows[rejected.UserId].Status,    Is.EqualTo("Rejected"));
            Assert.That(rows[suspDriver.UserId].Status,  Is.EqualTo("Suspended"));
            Assert.That(rows[suspManager.UserId].Status, Is.EqualTo("Suspended"));
            Assert.That(rows[noAppMgr.UserId].Status,    Is.EqualTo("Suspended"));
            Assert.That(rows[active.UserId].IsActive,    Is.True, "IsActive is kept");
            Assert.That(rows[pending.UserId].IsActive,   Is.False);
        });
    }

    [Test]
    public void Status_AnActiveManagerIsActive_WhateverTheApplicationSays()
    {
        Assert.That(UserStatuses.For(ActiveManager(), ApplicationStatus.Pending), Is.EqualTo("Active"));
        Assert.That(UserStatuses.For(ActiveManager(), ApplicationStatus.Rejected), Is.EqualTo("Active"));
    }

    [Test]
    public void Status_AnInactiveNonManagerIsSuspended_EvenWithAPendingApplication()
    {
        Assert.That(UserStatuses.For(Driver(active: false), ApplicationStatus.Pending), Is.EqualTo("Suspended"));
        Assert.That(UserStatuses.For(Admin(active: false), ApplicationStatus.Rejected), Is.EqualTo("Suspended"));
    }

    [Test]
    public async Task List_LoadsApplicationsInOneQuery_ForTheInactiveManagersOnly()
    {
        var m1 = InactiveManager();
        var m2 = InactiveManager();
        var m3 = InactiveManager();
        var activeManager = ActiveManager();
        var inactiveDriver = Driver(active: false);
        Page(m1, Driver(), m2, activeManager, inactiveDriver, m3);

        await _sut.GetAllUsersAsync(null, 1, 10);

        _apps.Verify(a => a.GetLatestStatusByUserIdsAsync(
            It.Is<IReadOnlyCollection<Guid>>(ids => ids.Count == 3 &&
                ids.Contains(m1.UserId) && ids.Contains(m2.UserId) && ids.Contains(m3.UserId)),
            It.IsAny<CancellationToken>()), Times.Once);
        _apps.Verify(a => a.GetLatestStatusByUserIdsAsync(
            It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()), Times.Once);
        _apps.Verify(a => a.GetByUserIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public async Task List_WithNoInactiveManagers_MakesNoApplicationQuery()
    {
        Page(Driver(), ActiveManager(), Driver(active: false), Admin());

        await _sut.GetAllUsersAsync(null, 1, 10);

        _apps.Verify(a => a.GetLatestStatusByUserIdsAsync(
            It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [TestCase(ApplicationStatus.Pending, "PendingApproval")]
    [TestCase(ApplicationStatus.Rejected, "Rejected")]
    [TestCase(ApplicationStatus.Approved, "Suspended")]
    public async Task GetById_HasTheSameStatus(ApplicationStatus latest, string expected)
    {
        var m = InactiveManager();
        Exists(m);
        LatestApplication((m, latest));

        Assert.That((await _sut.GetUserByIdAsync(m.UserId)).Status, Is.EqualTo(expected));
    }

    [Test]
    public async Task GetById_ActiveUser_DoesNotQueryApplications()
    {
        var d = Driver();
        Exists(d);

        Assert.That((await _sut.GetUserByIdAsync(d.UserId)).Status, Is.EqualTo("Active"));
        _apps.Verify(a => a.GetLatestStatusByUserIdsAsync(
            It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    // ── Suspend ──────────────────────────────────────────────────────────────

    [TestCase(true, "You can't delete your own account.")]
    [TestCase(false, "Admin accounts can't be deleted here.")]
    public void Delete_AnAdmin_Is409_AndNothingIsDeleted(bool self, string message)
    {
        var target = Admin();
        Exists(target);

        var ex = Assert.ThrowsAsync<InvalidOperationException>(
            () => _sut.DeleteUserAsync(self ? target.UserId : AdminActor, target.UserId, null));

        Assert.That(ex!.Message, Is.EqualTo(message));
        Assert.That(_auditRows, Is.Empty);
        _users.Verify(u => u.DeleteAsync(It.IsAny<User>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public async Task Delete_ADriver_StillWorks_AndIsAudited()
    {
        var target = Driver();
        Exists(target);

        await _sut.DeleteUserAsync(AdminActor, target.UserId, null);

        _users.Verify(u => u.DeleteAsync(target, It.IsAny<CancellationToken>()), Times.Once);
        Assert.That(_auditRows.Single().Action, Is.EqualTo("DELETE_USER"));
    }

    [Test]
    public void Suspend_Self_Is409_CheckedFirst()
    {
        // The caller is an admin AND the target: the self-check must win over the admin check.
        var me = Admin();
        Exists(me);

        var ex = Assert.ThrowsAsync<InvalidOperationException>(() => _sut.SuspendUserAsync(me.UserId, me.UserId, null));

        Assert.That(ex!.Message, Is.EqualTo("You can't suspend your own account."));
        AssertNothingChanged();
    }

    [Test]
    public void Suspend_AnotherAdmin_Is409_CheckedBeforeStatus()
    {
        // An INACTIVE admin: the admin check must win over the "not active" check.
        var other = Admin(active: false);
        Exists(other);

        var ex = Assert.ThrowsAsync<InvalidOperationException>(() => _sut.SuspendUserAsync(AdminActor, other.UserId, null));

        Assert.That(ex!.Message, Is.EqualTo("Admin accounts can't be suspended here."));
        AssertNothingChanged();
    }

    [Test]
    public void Suspend_ActiveAdmin_Is409()
    {
        var other = Admin();
        Exists(other);

        var ex = Assert.ThrowsAsync<InvalidOperationException>(() => _sut.SuspendUserAsync(AdminActor, other.UserId, null));

        Assert.That(ex!.Message, Is.EqualTo("Admin accounts can't be suspended here."));
    }

    private static IEnumerable<TestCaseData> NonActiveTargets()
    {
        yield return new TestCaseData((Func<User>)(() => Driver(active: false))).SetName("Suspend_AlreadySuspended_Is409");
        yield return new TestCaseData((Func<User>)InactiveManager).SetName("Suspend_PendingOrRejectedManager_Is409");
    }

    [TestCaseSource(nameof(NonActiveTargets))]
    public void Suspend_NonActiveUser_Is409(Func<User> make)
    {
        var target = make();
        Exists(target);

        var ex = Assert.ThrowsAsync<InvalidOperationException>(() => _sut.SuspendUserAsync(AdminActor, target.UserId, null));

        Assert.That(ex!.Message, Is.EqualTo("Only active users can be suspended."));
        AssertNothingChanged();
    }

    [Test]
    public async Task Suspend_ActiveUser_DeactivatesRevokesTokensAuditsAndPublishes()
    {
        var target = Driver();
        Exists(target);
        _tokens.Setup(t => t.RevokeAllActiveForUserAsync(target.UserId, It.IsAny<CancellationToken>())).ReturnsAsync(2);

        await _sut.SuspendUserAsync(AdminActor, target.UserId, "10.0.0.1");

        Assert.That(target.IsActive, Is.False);
        _users.Verify(r => r.UpdateAsync(target, It.IsAny<CancellationToken>()), Times.Once);
        _tokens.Verify(t => t.RevokeAllActiveForUserAsync(target.UserId, It.IsAny<CancellationToken>()), Times.Once);

        var audit = _auditRows.Single();
        Assert.That((audit.Action, audit.ActorId, audit.TargetId), Is.EqualTo(("SUSPEND_USER", AdminActor, target.UserId)));

        var evt = _events.Published.OfType<UserSuspendedEvent>().Single();
        Assert.That(evt.UserId, Is.EqualTo(target.UserId));
        Assert.That(_events.Published, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task Suspend_ActiveManager_IsAllowed()
    {
        var target = ActiveManager();
        Exists(target);

        await _sut.SuspendUserAsync(AdminActor, target.UserId, null);

        Assert.That(target.IsActive, Is.False);
        _tokens.Verify(t => t.RevokeAllActiveForUserAsync(target.UserId, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public void Suspend_UnknownUser_IsNotFound()
    {
        Assert.ThrowsAsync<KeyNotFoundException>(() => _sut.SuspendUserAsync(AdminActor, Guid.NewGuid(), null));
        AssertNothingChanged();
    }

    // ── Reactivate ───────────────────────────────────────────────────────────

    [TestCase(true)]
    [TestCase(false)]
    public void Reactivate_Admin_Is409(bool active)
    {
        var admin = Admin(active);
        Exists(admin);

        var ex = Assert.ThrowsAsync<InvalidOperationException>(() => _sut.ReactivateUserAsync(AdminActor, admin.UserId, null));

        Assert.That(ex!.Message, Is.EqualTo("Admin accounts can't be changed here."));
        AssertNothingChanged();
    }

    [TestCase(ApplicationStatus.Pending)]
    [TestCase(ApplicationStatus.Rejected)]
    public void Reactivate_PendingOrRejectedManager_Is409_AndStaysInactive(ApplicationStatus latest)
    {
        var m = InactiveManager();
        Exists(m);
        LatestApplication((m, latest));

        var ex = Assert.ThrowsAsync<InvalidOperationException>(() => _sut.ReactivateUserAsync(AdminActor, m.UserId, null));

        Assert.That(ex!.Message, Is.EqualTo(
            "Only suspended users can be reactivated. Approve pending managers from Manager Applications."));
        Assert.That(m.IsActive, Is.False, "must not bypass approve-manager");
        AssertNothingChanged();
    }

    [Test]
    public void Reactivate_ActiveUser_Is409()
    {
        var d = Driver();
        Exists(d);

        var ex = Assert.ThrowsAsync<InvalidOperationException>(() => _sut.ReactivateUserAsync(AdminActor, d.UserId, null));

        Assert.That(ex!.Message, Does.StartWith("Only suspended users can be reactivated."));
        AssertNothingChanged();
    }

    [Test]
    public async Task Reactivate_SuspendedDriver_Succeeds()
    {
        var d = Driver(active: false);
        Exists(d);

        await _sut.ReactivateUserAsync(AdminActor, d.UserId, null);

        Assert.That(d.IsActive, Is.True);
        _users.Verify(r => r.UpdateAsync(d, It.IsAny<CancellationToken>()), Times.Once);
        Assert.That(_auditRows.Single().Action, Is.EqualTo("REACTIVATE_USER"));
        Assert.That(_events.Published.OfType<UserReactivatedEvent>().Single().UserId, Is.EqualTo(d.UserId));
    }

    [Test]
    public async Task Reactivate_SuspendedApprovedManager_Succeeds()
    {
        var m = InactiveManager();
        Exists(m);
        LatestApplication((m, ApplicationStatus.Approved));

        await _sut.ReactivateUserAsync(AdminActor, m.UserId, null);

        Assert.That(m.IsActive, Is.True);
        Assert.That(_events.Published.OfType<UserReactivatedEvent>().Count(), Is.EqualTo(1));
    }

    // ── Paging clamp ─────────────────────────────────────────────────────────

    [TestCase(0, 0, 1, 1)]
    [TestCase(0, 10, 1, 10)]
    [TestCase(-4, 500, 1, 50)]
    [TestCase(1, 500, 1, 50)]
    [TestCase(3, 50, 3, 50)]
    [TestCase(2, 1, 2, 1)]
    public async Task Users_PagingIsClamped_BeforeTheQuery(int page, int size, int expectedPage, int expectedSize)
    {
        _users.Setup(r => r.GetAllAsync(It.IsAny<UserRole?>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
              .ReturnsAsync((Enumerable.Empty<User>(), 120));

        var result = await _sut.GetAllUsersAsync(null, page, size);

        _users.Verify(r => r.GetAllAsync(null, expectedPage, expectedSize, It.IsAny<CancellationToken>()), Times.Once);
        Assert.That((result.Page, result.PageSize), Is.EqualTo((expectedPage, expectedSize)));
        Assert.That(result.TotalPages, Is.EqualTo((int)Math.Ceiling(120 / (double)expectedSize)));
    }

    [TestCase(0, 0, 1, 1)]
    [TestCase(0, 10, 1, 10)]
    [TestCase(1, 500, 1, 50)]
    [TestCase(-1, -1, 1, 1)]
    public async Task ManagerApplications_PagingIsClamped_BeforeTheQuery(int page, int size, int expectedPage, int expectedSize)
    {
        _apps.Setup(a => a.GetAllAsync(It.IsAny<ApplicationStatus?>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
             .ReturnsAsync((Enumerable.Empty<ManagerApplication>(), 120));

        var result = await _sut.GetManagerApplicationsAsync(ApplicationStatus.Pending, page, size);

        _apps.Verify(a => a.GetAllAsync(ApplicationStatus.Pending, expectedPage, expectedSize, It.IsAny<CancellationToken>()), Times.Once);
        Assert.That((result.Page, result.PageSize), Is.EqualTo((expectedPage, expectedSize)));
        Assert.That(result.TotalPages, Is.EqualTo((int)Math.Ceiling(120 / (double)expectedSize)));
    }

    [Test]
    public async Task Paging_WithNoRows_HasZeroPages()
    {
        Page();

        var result = await _sut.GetAllUsersAsync(null, 0, 0);

        Assert.That((result.TotalCount, result.TotalPages), Is.EqualTo((0, 0)));
    }
}
