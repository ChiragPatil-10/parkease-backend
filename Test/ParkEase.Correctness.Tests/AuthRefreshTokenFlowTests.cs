using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Moq;
using ParkEase.Auth.Application.DTOs;
using ParkEase.Auth.Application.Interface;
using ParkEase.Auth.Application.Services;
using ParkEase.Auth.Domain.Entities;
using ParkEase.Auth.Domain.Enums;
using ParkEase.Auth.Domain.Interface;
using ParkEase.Auth.Infrastructure.Data;
using ParkEase.Auth.Infrastructure.Data.Repositories;
using ParkEase.Auth.Infrastructure.Options;
using ParkEase.Auth.Infrastructure.Services;

namespace ParkEase.Correctness.Tests;

/// <summary>
/// Real AuthService + TokenService + RefreshTokenRepository over an in-memory
/// database, so the hashing done on create and on lookup is exercised end to end.
/// </summary>
[TestFixture]
public class AuthRefreshTokenFlowTests
{
    private const string Email    = "flow.driver@example.com";
    private const string Password = "Driver@123";

    private AuthDbContext _db  = null!;
    private AuthService   _svc = null!;

    [SetUp]
    public async Task SetUp()
    {
        _db = new AuthDbContext(new DbContextOptionsBuilder<AuthDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

        var hasher = new PasswordHasher();
        var users  = new UserRepository(_db);
        await users.AddAsync(User.Create("Flow Driver", Email, hasher.Hash(Password), UserRole.Driver));

        _svc = new AuthService(
            users,
            new RefreshTokenRepository(_db),
            Mock.Of<IManagerApplicationRepository>(),
            hasher,
            new TokenService(Options.Create(new JwtOptions { Secret = new string('k', 48) })),
            Mock.Of<IGoogleOAuthService>(),
            Mock.Of<IEventPublisher>(), new NoTransaction(), Mock.Of<ILoginThrottle>(), Microsoft.Extensions.Logging.Abstractions.NullLogger<AuthService>.Instance);
    }

    [TearDown]
    public void TearDown() => _db.Dispose();

    private Task<AuthResponse> Login() => _svc.LoginAsync(new LoginRequest(Email, Password));

    [Test]
    public async Task Refresh_WithTheTokenFromLogin_ReturnsNewTokens()
    {
        var login = await Login();

        var refreshed = await _svc.RefreshTokenAsync(login.RefreshToken!);

        Assert.Multiple(() =>
        {
            Assert.That(refreshed.AccessToken, Is.Not.Empty);
            Assert.That(refreshed.RefreshToken, Is.Not.Null.And.Not.EqualTo(login.RefreshToken));
        });
    }

    [Test]
    public async Task Refresh_WithAnExchangedToken_LaterOn_EndsTheWholeSession()
    {
        var login     = await Login();
        var other     = await Login(); // another device
        var refreshed = await _svc.RefreshTokenAsync(login.RefreshToken!);
        await Age(AuthService.ReuseGrace + TimeSpan.FromSeconds(5));

        Assert.ThrowsAsync<UnauthorizedAccessException>(() => _svc.RefreshTokenAsync(login.RefreshToken!));

        // Nobody can tell the owner from the thief, so the newer token stops working too. Other devices go on.
        Assert.ThrowsAsync<UnauthorizedAccessException>(() => _svc.RefreshTokenAsync(refreshed.RefreshToken!));
        Assert.DoesNotThrowAsync(() => _svc.RefreshTokenAsync(other.RefreshToken!));
    }

    [Test]
    public async Task Refresh_FromASecondTab_RightAfterTheFirst_Works()
    {
        var login = await Login();
        await _svc.RefreshTokenAsync(login.RefreshToken!);

        Assert.DoesNotThrowAsync(() => _svc.RefreshTokenAsync(login.RefreshToken!));
    }

    [Test]
    public async Task AfterLogout_AnExchangedToken_IsUseless_EvenAtOnce()
    {
        var login     = await Login();
        var refreshed = await _svc.RefreshTokenAsync(login.RefreshToken!);
        await _svc.LogoutAsync(refreshed.RefreshToken!);

        Assert.ThrowsAsync<UnauthorizedAccessException>(() => _svc.RefreshTokenAsync(login.RefreshToken!));
    }

    /// <summary>Makes every exchange look older.</summary>
    private async Task Age(TimeSpan by)
    {
        foreach (var token in await _db.RefreshTokens.Where(t => t.RotatedAt != null).ToListAsync())
            _db.Entry(token).Property(t => t.RotatedAt).CurrentValue -= by;
        await _db.SaveChangesAsync();
    }

    [Test]
    public async Task Logout_WithTheTokenFromLogin_RevokesIt()
    {
        var login = await Login();

        await _svc.LogoutAsync(login.RefreshToken!);

        Assert.That(await _db.RefreshTokens.CountAsync(t => t.IsRevoked), Is.EqualTo(1),
            "logout must find and revoke the stored token");
        Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => _svc.RefreshTokenAsync(login.RefreshToken!));
    }

    [Test]
    public async Task LoginRefreshLogout_WithTheSameChainOfTokens()
    {
        var login     = await Login();
        var refreshed = await _svc.RefreshTokenAsync(login.RefreshToken!);

        await _svc.LogoutAsync(refreshed.RefreshToken!);

        Assert.Multiple(() =>
        {
            // Both tokens in the chain are now revoked: the rotated one by refresh, the new one by logout.
            Assert.That(_db.RefreshTokens.Count(t => t.IsRevoked), Is.EqualTo(2));
            Assert.ThrowsAsync<UnauthorizedAccessException>(
                () => _svc.RefreshTokenAsync(refreshed.RefreshToken!));
        });
    }

    [Test]
    public async Task Deactivate_EndsEverySession()
    {
        var phone  = await Login();
        var laptop = await Login();
        var user   = await _db.Users.SingleAsync();

        await _svc.DeactivateAsync(user.UserId);

        Assert.That(await _db.RefreshTokens.CountAsync(t => !t.IsRevoked), Is.EqualTo(0));
        Assert.ThrowsAsync<UnauthorizedAccessException>(() => _svc.RefreshTokenAsync(phone.RefreshToken!));
        Assert.ThrowsAsync<UnauthorizedAccessException>(() => _svc.RefreshTokenAsync(laptop.RefreshToken!));
    }

    [Test]
    public async Task Deactivate_IsRefusedForAnAdmin_AndTheSessionGoesOn()
    {
        var hasher = new PasswordHasher();
        var admin  = User.Create("Admin", "admin@example.com", hasher.Hash(Password), UserRole.Admin);
        await new UserRepository(_db).AddAsync(admin);
        var login = await _svc.LoginAsync(new LoginRequest("admin@example.com", Password));

        // InvalidOperationException becomes 409.
        var ex = Assert.ThrowsAsync<InvalidOperationException>(() => _svc.DeactivateAsync(admin.UserId));

        Assert.That(ex!.Message, Is.EqualTo(AdminService.CannotDeactivateAdmin));
        Assert.That((await _db.Users.SingleAsync(u => u.UserId == admin.UserId)).IsActive, Is.True);
        Assert.DoesNotThrowAsync(() => _svc.RefreshTokenAsync(login.RefreshToken!));
    }

    [Test]
    public async Task Refresh_ForAnInactiveUser_IsRejected_EvenWithAnUnrevokedToken()
    {
        var login = await Login();
        var user  = await _db.Users.SingleAsync();
        user.Deactivate();
        await _db.SaveChangesAsync();

        Assert.ThrowsAsync<UnauthorizedAccessException>(() => _svc.RefreshTokenAsync(login.RefreshToken!));
        Assert.That(await _db.RefreshTokens.CountAsync(), Is.EqualTo(1), "no new token was issued");
    }

    [Test]
    public async Task Refresh_WithAnUnknownToken_IsRejected()
    {
        await Login();

        Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => _svc.RefreshTokenAsync("not-a-real-refresh-token"));
    }
}
