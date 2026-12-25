using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using ParkEase.Auth.API.Middleware;
using ParkEase.Auth.Application.Interface;
using ParkEase.Auth.Application.Services;
using ParkEase.Auth.Domain.Entities;
using ParkEase.Auth.Domain.Enums;
using ParkEase.Auth.Domain.Interface;
using ParkEase.Auth.Infrastructure.Data;
using ParkEase.Auth.Infrastructure.Data.Repositories;

namespace ParkEase.Auth.Tests.Unit;

/// <summary>The real Auth repositories (EF in-memory) and the real 409 mapping.</summary>
[TestFixture]
public class AdminRepositoryTests
{
    private AuthDbContext _db = null!;

    [SetUp]
    public void SetUp()
        => _db = new AuthDbContext(new DbContextOptionsBuilder<AuthDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    [TearDown] public void TearDown() => _db.Dispose();

    private async Task<User> AddManagerAsync()
    {
        var u = User.CreatePendingManager("Max Manager", $"m{Guid.NewGuid():N}@example.test", "hash");
        _db.Users.Add(u);
        await _db.SaveChangesAsync();
        return u;
    }

    private async Task<ManagerApplication> AddApplicationAsync(User u, ApplicationStatus status, DateTime createdAt)
    {
        var app = ManagerApplication.Create(u.UserId, u.FullName, u.Email, "9999999999", "Biz", "Addr");
        if (status == ApplicationStatus.Approved) app.Approve();
        if (status == ApplicationStatus.Rejected) app.Reject();
        _db.ManagerApplications.Add(app);
        _db.Entry(app).Property(a => a.CreatedAt).CurrentValue = createdAt;
        await _db.SaveChangesAsync();
        return app;
    }

    // ── approving a manager is one commit (BE-032) ───────────────────────────

    [Test]
    public async Task Approve_WhenTheSecondSaveFails_NeverLeavesAnApprovedApplicationWithAnInactiveUser()
    {
        var user = await AddManagerAsync();
        var app  = await AddApplicationAsync(user, ApplicationStatus.Pending, DateTime.UtcNow);

        var users = new Mock<IUserRepository>();
        users.Setup(r => r.GetByIdAsync(user.UserId, It.IsAny<CancellationToken>())).ReturnsAsync(user);
        users.Setup(r => r.UpdateAsync(user, It.IsAny<CancellationToken>())).ThrowsAsync(new TimeoutException());
        var sut  = new AdminService(users.Object, Mock.Of<IAuditLogRepository>(),
            new ManagerApplicationRepository(_db), new RefreshTokenRepository(_db), Mock.Of<IEventPublisher>(), new NoTransaction());

        Assert.ThrowsAsync<TimeoutException>(() => sut.ApproveManagerAsync(Guid.NewGuid(), app.ApplicationId, null));

        var savedApp  = await _db.ManagerApplications.AsNoTracking().SingleAsync();
        var savedUser = await _db.Users.AsNoTracking().SingleAsync();
        Assert.That((savedApp.Status, savedUser.IsActive), Is.EqualTo((ApplicationStatus.Approved, true)));
    }

    // ── latest application wins ──────────────────────────────────────────────

    [Test]
    public async Task LatestApplication_Wins_WhenAManagerHasSeveral()
    {
        var reapplied = await AddManagerAsync();      // rejected, then applied again (pending)
        var rejectedLast = await AddManagerAsync();   // pending long ago, rejected most recently
        var t0 = DateTime.UtcNow.AddDays(-10);
        await AddApplicationAsync(reapplied, ApplicationStatus.Rejected, t0);
        await AddApplicationAsync(reapplied, ApplicationStatus.Pending, t0.AddDays(5));
        await AddApplicationAsync(rejectedLast, ApplicationStatus.Pending, t0);
        await AddApplicationAsync(rejectedLast, ApplicationStatus.Approved, t0.AddDays(1));
        await AddApplicationAsync(rejectedLast, ApplicationStatus.Rejected, t0.AddDays(2));

        var latest = await new ManagerApplicationRepository(_db)
            .GetLatestStatusByUserIdsAsync(new[] { reapplied.UserId, rejectedLast.UserId });

        Assert.That(latest[reapplied.UserId], Is.EqualTo(ApplicationStatus.Pending));
        Assert.That(latest[rejectedLast.UserId], Is.EqualTo(ApplicationStatus.Rejected));
    }

    [Test]
    public async Task LatestApplication_EndToEnd_ThroughTheService()
    {
        var reapplied = await AddManagerAsync();
        var t0 = DateTime.UtcNow.AddDays(-3);
        await AddApplicationAsync(reapplied, ApplicationStatus.Rejected, t0);
        await AddApplicationAsync(reapplied, ApplicationStatus.Pending, t0.AddDays(1));

        var sut = new AdminService(new UserRepository(_db), Mock.Of<IAuditLogRepository>(),
            new ManagerApplicationRepository(_db), new RefreshTokenRepository(_db), Mock.Of<IEventPublisher>(), new NoTransaction());

        Assert.That((await sut.GetUserByIdAsync(reapplied.UserId)).Status, Is.EqualTo("PendingApproval"));
        Assert.That((await sut.GetAllUsersAsync(null, 1, 10)).Items.Single().Status, Is.EqualTo("PendingApproval"));
    }

    [Test]
    public async Task LatestApplication_OnlyReturnsTheRequestedUsers_AndSkipsUsersWithNone()
    {
        var a = await AddManagerAsync();
        var b = await AddManagerAsync();
        var noApp = await AddManagerAsync();
        await AddApplicationAsync(a, ApplicationStatus.Pending, DateTime.UtcNow);
        await AddApplicationAsync(b, ApplicationStatus.Rejected, DateTime.UtcNow);

        var latest = await new ManagerApplicationRepository(_db)
            .GetLatestStatusByUserIdsAsync(new[] { a.UserId, noApp.UserId });

        Assert.That(latest.Keys, Is.EquivalentTo(new[] { a.UserId }));
    }

    [Test]
    public async Task LatestApplication_EmptyInput_ReturnsEmpty()
        => Assert.That(await new ManagerApplicationRepository(_db).GetLatestStatusByUserIdsAsync(Array.Empty<Guid>()),
            Is.Empty);

    // ── refresh token revocation ─────────────────────────────────────────────

    [Test]
    public async Task RevokeAll_RevokesOnlyThatUsersActiveTokens()
    {
        var user = await AddManagerAsync();
        var other = await AddManagerAsync();
        var active1 = RefreshToken.Create(user.UserId, "h1", DateTime.UtcNow.AddDays(1));
        var active2 = RefreshToken.Create(user.UserId, "h2", DateTime.UtcNow.AddDays(1));
        var alreadyRevoked = RefreshToken.Create(user.UserId, "h3", DateTime.UtcNow.AddDays(1));
        alreadyRevoked.Revoke();
        var expired = RefreshToken.Create(user.UserId, "h4", DateTime.UtcNow.AddDays(1));
        var othersToken = RefreshToken.Create(other.UserId, "h5", DateTime.UtcNow.AddDays(1));
        _db.RefreshTokens.AddRange(active1, active2, alreadyRevoked, expired, othersToken);
        _db.Entry(expired).Property(t => t.ExpiresAt).CurrentValue = DateTime.UtcNow.AddMinutes(-1);
        await _db.SaveChangesAsync();

        var count = await new RefreshTokenRepository(_db).RevokeAllActiveForUserAsync(user.UserId);

        Assert.That(count, Is.EqualTo(2));
        _db.ChangeTracker.Clear();
        var stored = await _db.RefreshTokens.ToDictionaryAsync(t => t.TokenHash);
        Assert.Multiple(() =>
        {
            Assert.That(stored["h1"].IsRevoked, Is.True);
            Assert.That(stored["h2"].IsRevoked, Is.True);
            Assert.That(stored["h5"].IsRevoked, Is.False, "another user's token is untouched");
            Assert.That(stored["h1"].IsValid(), Is.False, "a revoked token can no longer refresh");
        });
    }

    [Test]
    public async Task Suspend_EndToEnd_RevokesRefreshTokens()
    {
        var driver = User.Create("Dee Driver", "d@example.test", "hash", UserRole.Driver);
        _db.Users.Add(driver);
        _db.RefreshTokens.Add(RefreshToken.Create(driver.UserId, "rt", DateTime.UtcNow.AddDays(1)));
        await _db.SaveChangesAsync();

        var sut = new AdminService(new UserRepository(_db), Mock.Of<IAuditLogRepository>(),
            new ManagerApplicationRepository(_db), new RefreshTokenRepository(_db), Mock.Of<IEventPublisher>(), new NoTransaction());

        await sut.SuspendUserAsync(Guid.NewGuid(), driver.UserId, null);

        _db.ChangeTracker.Clear();
        Assert.That((await _db.Users.SingleAsync()).IsActive, Is.False);
        Assert.That((await _db.RefreshTokens.SingleAsync()).IsRevoked, Is.True);
    }

    // ── stable paging ────────────────────────────────────────────────────────

    [Test]
    public async Task UserPaging_IsStable_WhenCreatedAtTies()
    {
        var same = DateTime.UtcNow.AddDays(-1);
        for (var i = 0; i < 9; i++)
        {
            var u = User.Create($"U{i}", $"u{i}@example.test", "hash", UserRole.Driver);
            _db.Users.Add(u);
            _db.Entry(u).Property(x => x.CreatedAt).CurrentValue = same;
        }
        await _db.SaveChangesAsync();
        var repo = new UserRepository(_db);

        var seen = new List<Guid>();
        for (var page = 1; page <= 3; page++)
            seen.AddRange((await repo.GetAllAsync(null, page, 3)).Items.Select(u => u.UserId));

        Assert.That(seen, Is.Unique.And.Count.EqualTo(9));
        Assert.That(seen, Is.EqualTo(seen.OrderBy(g => g).ToList()), "ties are broken by id");
    }

    [Test]
    public async Task ApplicationPaging_IsStable_WhenCreatedAtTies()
    {
        var m = await AddManagerAsync();
        var same = DateTime.UtcNow.AddDays(-1);
        for (var i = 0; i < 6; i++)
            await AddApplicationAsync(m, ApplicationStatus.Pending, same);
        var repo = new ManagerApplicationRepository(_db);

        var seen = new List<Guid>();
        for (var page = 1; page <= 3; page++)
            seen.AddRange((await repo.GetAllAsync(null, page, 2)).Items.Select(a => a.ApplicationId));

        Assert.That(seen, Is.Unique.And.Count.EqualTo(6));
    }

    [Test]
    public async Task UserPaging_KeepsNewestFirst()
    {
        var older = User.Create("Old", "old@example.test", "hash", UserRole.Driver);
        var newer = User.Create("New", "new@example.test", "hash", UserRole.Driver);
        _db.Users.AddRange(older, newer);
        _db.Entry(older).Property(x => x.CreatedAt).CurrentValue = DateTime.UtcNow.AddDays(-2);
        await _db.SaveChangesAsync();

        var items = (await new UserRepository(_db).GetAllAsync(null, 1, 10)).Items.ToList();

        Assert.That(items.Select(u => u.FullName), Is.EqualTo(new[] { "New", "Old" }));
    }

    // ── 409 mapping (verified against the real middleware) ───────────────────

    [TestCase(AdminService.CannotSuspendSelf)]
    [TestCase(AdminService.CannotSuspendAdmin)]
    [TestCase(AdminService.OnlyActiveCanBeSuspended)]
    [TestCase(AdminService.CannotChangeAdmin)]
    [TestCase(AdminService.OnlySuspendedCanBeReactivated)]
    public async Task RuleViolations_Become409_WithTheMessage(string message)
    {
        var middleware = new ExceptionHandlingMiddleware(
            _ => throw new InvalidOperationException(message), NullLogger<ExceptionHandlingMiddleware>.Instance);
        var ctx = new DefaultHttpContext();
        ctx.Response.Body = new MemoryStream();

        await middleware.InvokeAsync(ctx);

        ctx.Response.Body.Position = 0;
        using var body = await JsonDocument.ParseAsync(ctx.Response.Body);
        Assert.That(ctx.Response.StatusCode, Is.EqualTo(409));
        Assert.That(body.RootElement.GetProperty("success").GetBoolean(), Is.False);
        Assert.That(body.RootElement.GetProperty("message").GetString(), Is.EqualTo(message));
    }
}
