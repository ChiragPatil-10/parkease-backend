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
            new PasswordHasher(), tokens, Mock.Of<IGoogleOAuthService>(), Mock.Of<IEventPublisher>(), new NoTransaction(), Mock.Of<ILoginThrottle>(), Microsoft.Extensions.Logging.Abstractions.NullLogger<AuthService>.Instance);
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

    private const string Password = "Password1!";
    private static readonly string PasswordHash = new PasswordHasher().Hash(Password);

    private static User InactiveManager()
        => User.CreatePendingManager("Max Manager", $"m{Guid.NewGuid():N}@example.test", PasswordHash);

    /// <summary>The state messages are only for someone who knows the password (BE-015).</summary>
    [Test]
    public void AWrongPassword_NeverRevealsTheAccountState()
    {
        var suspended = User.Create("Dee Driver", "dee@example.test", PasswordHash, UserRole.Driver);
        suspended.Deactivate();

        foreach (var user in new[] { InactiveManager(), suspended })
        {
            _users.Setup(r => r.GetByEmailAsync(user.Email, It.IsAny<CancellationToken>())).ReturnsAsync(user);

            var ex = Assert.ThrowsAsync<UnauthorizedAccessException>(
                () => _sut.LoginAsync(new LoginRequest(user.Email, "WrongPassword1!")))!;

            Assert.That(ex.Message, Is.EqualTo("Invalid email or password."));
        }
        _apps.VerifyNoOtherCalls();
    }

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
        var driver = User.Create("Dee Driver", $"d{Guid.NewGuid():N}@example.test", PasswordHash, UserRole.Driver);
        driver.Deactivate();

        Assert.That(LoginMessage(driver, null), Is.EqualTo(Suspended));
        _apps.Verify(a => a.GetLatestStatusByUserIdsAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
