using System.Security.Cryptography;
using Microsoft.Extensions.Options;
using Moq;
using NUnit.Framework;
using ParkEase.Auth.Application.DTOs;
using ParkEase.Auth.Application.Interface;
using ParkEase.Auth.Application.Services;
using ParkEase.Auth.Domain.Entities;
using ParkEase.Auth.Domain.Enums;
using ParkEase.Auth.Domain.Interface;
using ParkEase.Auth.Infrastructure.Options;
using ParkEase.Auth.Infrastructure.Services;

namespace ParkEase.Auth.Tests.Unit;

[TestFixture]
public class AuthServiceTests
{
    // ── Helpers ───────────────────────────────────────────────────────────

    // A random signing key generated per run — never a committed value.
    private static TokenService BuildTokenService() =>
        new(Options.Create(new JwtOptions
        {
            Secret                   = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48)),
            AccessTokenExpiryMinutes = 60,
            RefreshTokenExpiryDays   = 30
        }));

    private static (
        AuthService Service,
        Mock<IUserRepository> UserRepo,
        Mock<IRefreshTokenRepository> TokenRepo,
        Mock<IManagerApplicationRepository> ManagerRepo
    )
    BuildSut()
    {
        var userRepoMock    = new Mock<IUserRepository>();
        var tokenRepoMock   = new Mock<IRefreshTokenRepository>();
        var managerRepoMock = new Mock<IManagerApplicationRepository>();

        var service = new AuthService(
            userRepoMock.Object,
            tokenRepoMock.Object,
            managerRepoMock.Object,
            new PasswordHasher(),
            BuildTokenService(),
            Mock.Of<IGoogleOAuthService>(),
            Mock.Of<IEventPublisher>(), new NoTransaction(), Mock.Of<ILoginThrottle>(), Microsoft.Extensions.Logging.Abstractions.NullLogger<AuthService>.Instance);

        return (service, userRepoMock, tokenRepoMock, managerRepoMock);
    }

    // ── DRIVER REGISTER ───────────────────────────────────────────────────

    [Test]
    public async Task RegisterDriver_NewEmail_ReturnsAuthResponseWithJwt()
    {
        var (sut, repo, tokenRepo, _) = BuildSut();

        repo.Setup(r => r.EmailExistsAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        repo.Setup(r => r.AddAsync(It.IsAny<User>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        tokenRepo.Setup(t => t.AddAsync(It.IsAny<RefreshToken>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        var request = new RegisterDriverRequest("Alice Smith", "alice@example.com", "Secret1!");

        var result = await sut.RegisterDriverAsync(request);

        Assert.That(result, Is.Not.Null);
        Assert.That(result.AccessToken, Is.Not.Empty);
        Assert.That(result.RefreshToken, Is.Not.Empty);
        Assert.That(result.User.Email, Is.EqualTo("alice@example.com"));
    }

    [Test]
    public async Task RegisterDriver_AlwaysAssignsDriverRole()
    {
        var (sut, repo, tokenRepo, _) = BuildSut();

        repo.Setup(r => r.EmailExistsAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        repo.Setup(r => r.AddAsync(It.IsAny<User>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        tokenRepo.Setup(t => t.AddAsync(It.IsAny<RefreshToken>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        var result = await sut.RegisterDriverAsync(
            new RegisterDriverRequest("Alice Smith", "alice@example.com", "Secret1!"));

        Assert.That(result.User.Role, Is.EqualTo("Driver"));
    }

    [Test]
    public void RegisterDriver_DuplicateEmail_ThrowsInvalidOperationException()
    {
        var (sut, repo, _, _) = BuildSut();

        repo.Setup(r => r.EmailExistsAsync("alice@example.com", It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var request = new RegisterDriverRequest("Alice Smith", "alice@example.com", "Secret1!");

        Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await sut.RegisterDriverAsync(request));
    }

    // ── MANAGER REGISTER ──────────────────────────────────────────────────

    [Test]
    public async Task RegisterManager_CreatesPendingUser()
    {
        var (sut, repo, _, managerRepo) = BuildSut();

        repo.Setup(r => r.EmailExistsAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        repo.Setup(r => r.AddAsync(It.IsAny<User>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        managerRepo.Setup(m => m.AddAsync(It.IsAny<ManagerApplication>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        var request = new RegisterManagerRequest(
            "Alice",
            "alice@example.com",
            "Password1!",
            "9999999999",
            "My Parking",
            "City Center"
        );

        var result = await sut.RegisterManagerAsync(request);

        Assert.That(result, Is.Not.Null);
    }

    // ── LOGIN ─────────────────────────────────────────────────────────────

    [Test]
    public async Task Login_ValidCredentials_ReturnsAuthResponse()
    {
        var (sut, repo, tokenRepo, _) = BuildSut();

        var hash = BCrypt.Net.BCrypt.HashPassword("Secret1!");
        var user = User.Create("Alice", "alice@example.com", hash, UserRole.Driver);

        repo.Setup(r => r.GetByEmailAsync("alice@example.com", It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);

        tokenRepo.Setup(t => t.AddAsync(It.IsAny<RefreshToken>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        var result = await sut.LoginAsync(new LoginRequest("alice@example.com", "Secret1!"));

        Assert.That(result, Is.Not.Null);
        Assert.That(result.AccessToken, Is.Not.Empty);
        Assert.That(result.RefreshToken, Is.Not.Empty);
    }

    [Test]
    public void Login_WrongPassword_ThrowsUnauthorizedAccessException()
    {
        var (sut, repo, _, _) = BuildSut();

        var hash = BCrypt.Net.BCrypt.HashPassword("CorrectPassword1!");
        var user = User.Create("Alice", "alice@example.com", hash, UserRole.Driver);

        repo.Setup(r => r.GetByEmailAsync("alice@example.com", It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);

        Assert.ThrowsAsync<UnauthorizedAccessException>(async () =>
            await sut.LoginAsync(new LoginRequest("alice@example.com", "WrongPassword1!")));
    }

    [Test]
    public void Login_UnknownEmail_ThrowsUnauthorizedAccessException()
    {
        var (sut, repo, _, _) = BuildSut();

        repo.Setup(r => r.GetByEmailAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((User?)null);

        Assert.ThrowsAsync<UnauthorizedAccessException>(async () =>
            await sut.LoginAsync(new LoginRequest("nobody@example.com", "Password1!")));
    }

    [Test]
    public void Login_SuspendedUser_ThrowsUnauthorizedAccessException()
    {
        var (sut, repo, _, _) = BuildSut();

        var hash = BCrypt.Net.BCrypt.HashPassword("Secret1!");
        var user = User.Create("Alice", "alice@example.com", hash, UserRole.Driver);
        user.Deactivate();

        repo.Setup(r => r.GetByEmailAsync("alice@example.com", It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);

        var ex = Assert.ThrowsAsync<UnauthorizedAccessException>(async () =>
            await sut.LoginAsync(new LoginRequest("alice@example.com", "Secret1!")));
        Assert.That(ex!.Message, Is.EqualTo("Account is suspended. Contact support."));
    }

    [Test]
    public void Login_UnapprovedManager_ShouldFail()
    {
        var (sut, repo, _, managerRepo) = BuildSut();

        var hash = BCrypt.Net.BCrypt.HashPassword("Password1!");

        var user = User.Create("Alice", "alice@example.com", hash, UserRole.Manager);
        user.Deactivate(); // not approved

        repo.Setup(r => r.GetByEmailAsync("alice@example.com", It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);
        managerRepo.Setup(m => m.GetLatestStatusByUserIdsAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, ApplicationStatus> { [user.UserId] = ApplicationStatus.Pending });

        var ex = Assert.ThrowsAsync<UnauthorizedAccessException>(async () =>
            await sut.LoginAsync(new LoginRequest("alice@example.com", "Password1!")));
        Assert.That(ex!.Message, Is.EqualTo("Your manager account is pending admin approval."));
    }

    // ── JWT ───────────────────────────────────────────────────────────────

    [Test]
    public async Task RegisterDriver_JwtExpiresAt_IsInFuture()
    {
        var (sut, repo, tokenRepo, _) = BuildSut();

        repo.Setup(r => r.EmailExistsAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        repo.Setup(r => r.AddAsync(It.IsAny<User>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        tokenRepo.Setup(t => t.AddAsync(It.IsAny<RefreshToken>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        var result = await sut.RegisterDriverAsync(
            new RegisterDriverRequest("Test User", "test@example.com", "Password1!"));

        Assert.That(result.ExpiresAt, Is.GreaterThan(DateTime.UtcNow));
    }
}