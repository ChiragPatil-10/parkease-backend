using Microsoft.Extensions.Options;
using Moq;
using ParkEase.Auth.Application.DTOs;
using ParkEase.Auth.Application.Interface;
using ParkEase.Auth.Application.Services;
using ParkEase.Auth.Domain.Entities;
using ParkEase.Auth.Domain.Enums;
using ParkEase.Auth.Domain.Interface;
using ParkEase.Auth.Infrastructure.Options;
using ParkEase.Auth.Infrastructure.Services;

namespace ParkEase.Auth.Tests.Unit;

/// <summary>Which message an inactive user sees at login (LT-04).</summary>
[TestFixture]
public class LoginInactiveManagerMessageTests
{
    private const string Pending   = "Your manager account is pending admin approval.";
    private const string Rejected  = "Your manager application was not approved. Check your email for details.";
    private const string Suspended = "Account is suspended. Contact support.";

    private Mock<IUserRepository> _users = null!;
    private Mock<IManagerApplicationRepository> _apps = null!;
    private AuthService _sut = null!;

    [SetUp]
    public void SetUp()
    {
        _users = new Mock<IUserRepository>();
        _apps  = new Mock<IManagerApplicationRepository>();
        var tokens = new TokenService(Options.Create(new JwtOptions
        {
            Secret = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(48)),
            AccessTokenExpiryMinutes = 60,
            RefreshTokenExpiryDays = 30
        }));
        _sut = new AuthService(_users.Object, Mock.Of<IRefreshTokenRepository>(), _apps.Object,
            new PasswordHasher(), tokens, Mock.Of<IGoogleOAuthService>(), Mock.Of<IEventPublisher>());
    }

    private string LoginMessage(User user, ApplicationStatus? latest)
    {
        _users.Setup(r => r.GetByEmailAsync(user.Email, It.IsAny<CancellationToken>())).ReturnsAsync(user);
        var map = new Dictionary<Guid, ApplicationStatus>();
        if (latest is { } s) map[user.UserId] = s;
        _apps.Setup(a => a.GetLatestStatusByUserIdsAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
             .ReturnsAsync(map);

        var ex = Assert.ThrowsAsync<UnauthorizedAccessException>(
            async () => await _sut.LoginAsync(new LoginRequest(user.Email, "Password1!")));
        return ex!.Message;
    }

    private static User InactiveManager()
        => User.CreatePendingManager("Max Manager", $"m{Guid.NewGuid():N}@example.test", "hash");

    [Test]
    public void PendingManager_SeesThePendingMessage()
        => Assert.That(LoginMessage(InactiveManager(), ApplicationStatus.Pending), Is.EqualTo(Pending));

    [Test]
    public void RejectedManager_SeesTheRejectedMessage()
        => Assert.That(LoginMessage(InactiveManager(), ApplicationStatus.Rejected), Is.EqualTo(Rejected));

    [Test]
    public void ApprovedThenSuspendedManager_SeesTheSuspendedMessage()
        => Assert.That(LoginMessage(InactiveManager(), ApplicationStatus.Approved), Is.EqualTo(Suspended));

    [Test]
    public void InactiveManagerWithNoApplication_SeesTheSuspendedMessage()
        => Assert.That(LoginMessage(InactiveManager(), null), Is.EqualTo(Suspended));

    [Test]
    public void SuspendedDriver_SeesTheSuspendedMessage_WithoutAnApplicationLookup()
    {
        var driver = User.Create("Dee Driver", $"d{Guid.NewGuid():N}@example.test", "hash", UserRole.Driver);
        driver.Deactivate();

        Assert.That(LoginMessage(driver, null), Is.EqualTo(Suspended));
        _apps.Verify(a => a.GetLatestStatusByUserIdsAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
