using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Moq;
using ParkEase.Auth.Application.DTOs;
using ParkEase.Auth.Application.Interface;
using ParkEase.Auth.Application.Services;
using ParkEase.Auth.Application.Validators;
using ParkEase.Auth.Domain.Entities;
using ParkEase.Auth.Domain.Enums;
using ParkEase.Auth.Domain.Events;
using ParkEase.Auth.Domain.Interface;
using ParkEase.Auth.Infrastructure.Data;
using ParkEase.Auth.Infrastructure.Data.Repositories;
using ParkEase.Auth.Infrastructure.Options;
using ParkEase.Auth.Infrastructure.Services;

namespace ParkEase.Auth.Tests.Unit;

/// <summary>Change password revokes refresh tokens; profile keeps what is not sent.</summary>
[TestFixture]
public class ProfileAndPasswordChangeTests
{
    private AuthDbContext _db = null!;
    private readonly PasswordHasher _hasher = new();
    private Mock<IEventPublisher> _events = null!;
    private AuthService _sut = null!;

    [SetUp]
    public void SetUp()
    {
        _db = new AuthDbContext(new DbContextOptionsBuilder<AuthDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        _events = new Mock<IEventPublisher>();
        var tokens = new TokenService(Options.Create(new JwtOptions
        {
            Secret                   = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48)),
            AccessTokenExpiryMinutes = 60,
            RefreshTokenExpiryDays   = 30
        }));
        _sut = new AuthService(
            new UserRepository(_db), new RefreshTokenRepository(_db), Mock.Of<IManagerApplicationRepository>(),
            _hasher, tokens, Mock.Of<IGoogleOAuthService>(), _events.Object, new NoTransaction(), Mock.Of<ILoginThrottle>(), Microsoft.Extensions.Logging.Abstractions.NullLogger<AuthService>.Instance);
    }

    [TearDown] public void TearDown() => _db.Dispose();

    private async Task<User> AddUserAsync(string? phone = "98765 43210")
    {
        var u = User.Create("Alice", "alice@example.test", _hasher.Hash("OldPass1"), UserRole.Driver, phone);
        _db.Users.Add(u);
        await _db.SaveChangesAsync();
        return u;
    }

    // ── change password ──────────────────────────────────────────────────────

    [Test]
    public async Task ChangePassword_RevokesEveryRefreshToken_AndStillSendsTheChangedEvent()
    {
        var user = await AddUserAsync();
        _db.RefreshTokens.Add(RefreshToken.Create(user.UserId, "h1", DateTime.UtcNow.AddDays(3)));
        _db.RefreshTokens.Add(RefreshToken.Create(user.UserId, "h2", DateTime.UtcNow.AddDays(3)));
        await _db.SaveChangesAsync();

        await _sut.ChangePasswordAsync(user.UserId, new ChangePasswordRequest("OldPass1", "NewPass1"));

        Assert.Multiple(() =>
        {
            Assert.That(_db.RefreshTokens.All(t => t.IsRevoked), Is.True);
            Assert.That(_hasher.Verify("NewPass1", _db.Users.Single().PasswordHash!), Is.True);
        });
        _events.Verify(e => e.PublishAsync(It.IsAny<PasswordChangedEvent>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task ChangePassword_WrongOldPassword_RevokesNothing()
    {
        var user = await AddUserAsync();
        _db.RefreshTokens.Add(RefreshToken.Create(user.UserId, "h1", DateTime.UtcNow.AddDays(3)));
        await _db.SaveChangesAsync();

        Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => _sut.ChangePasswordAsync(user.UserId, new ChangePasswordRequest("Wrong123", "NewPass1")));

        Assert.That(_db.RefreshTokens.Single().IsRevoked, Is.False);
    }

    // ── profile ──────────────────────────────────────────────────────────────

    [Test]
    public async Task GetProfile_ReturnsPhone_AndProfilePicUrl()
    {
        var user = await AddUserAsync("98765 43210");
        await _sut.UpdateProfileAsync(user.UserId, new UpdateProfileRequest("Alice", null, "https://img.example.test/a.png"));

        var dto = await _sut.GetProfileAsync(user.UserId);

        Assert.Multiple(() =>
        {
            Assert.That(dto.Phone, Is.EqualTo("98765 43210"));
            Assert.That(dto.ProfilePicUrl, Is.EqualTo("https://img.example.test/a.png"));
        });
    }

    [Test]
    public async Task UpdateProfile_WithoutPhoneOrPicture_KeepsTheStoredValues()
    {
        var user = await AddUserAsync("98765 43210");
        await _sut.UpdateProfileAsync(user.UserId, new UpdateProfileRequest("Alice", null, "https://img.example.test/a.png"));

        var dto = await _sut.UpdateProfileAsync(user.UserId, new UpdateProfileRequest("Alice B", null, null));

        Assert.Multiple(() =>
        {
            Assert.That(dto.FullName, Is.EqualTo("Alice B"));
            Assert.That(dto.Phone, Is.EqualTo("98765 43210"));
            Assert.That(dto.ProfilePicUrl, Is.EqualTo("https://img.example.test/a.png"));
        });
    }

    [Test]
    public async Task UpdateProfile_WithPhone_UpdatesIt()
    {
        var user = await AddUserAsync("98765 43210");

        var dto = await _sut.UpdateProfileAsync(user.UserId, new UpdateProfileRequest("Alice", "+91 11111 22222", null));

        Assert.That(dto.Phone, Is.EqualTo("+91 11111 22222"));
    }

    [Test]
    public async Task UpdateProfile_EmptyStrings_ClearPhoneAndPicture()
    {
        var user = await AddUserAsync("98765 43210");
        await _sut.UpdateProfileAsync(user.UserId, new UpdateProfileRequest("Alice", null, "https://img.example.test/a.png"));

        var dto = await _sut.UpdateProfileAsync(user.UserId, new UpdateProfileRequest("Alice", "", ""));

        Assert.Multiple(() =>
        {
            Assert.That(dto.Phone, Is.Null);
            Assert.That(dto.ProfilePicUrl, Is.Null);
        });
    }

    [TestCase("https://img.example.test/a.png", true)]
    [TestCase("http://img.example.test/a.png", true)]
    [TestCase("javascript:alert(1)", false)]
    [TestCase("data:text/html,x", false)]
    [TestCase("file:///c:/a.png", false)]
    public void ProfileValidator_OnlyAcceptsWebAddressesForThePicture(string url, bool valid)
        => Assert.That(new UpdateProfileRequestValidator()
            .Validate(new UpdateProfileRequest("Alice", null, url)).IsValid, Is.EqualTo(valid));

    [Test]
    public void ProfileValidator_AcceptsEmptyToClear_AndKeepsTheExistingRules()
    {
        var v = new UpdateProfileRequestValidator();

        Assert.Multiple(() =>
        {
            Assert.That(v.Validate(new UpdateProfileRequest("Alice", "", "")).IsValid, Is.True);
            Assert.That(v.Validate(new UpdateProfileRequest("Alice", null, null)).IsValid, Is.True);
            Assert.That(v.Validate(new UpdateProfileRequest("Alice", "abc", null)).Errors.Select(e => e.ErrorMessage),
                Does.Contain("Phone can contain digits, spaces, + or - only."));
            Assert.That(v.Validate(new UpdateProfileRequest("", null, null)).Errors.Single().ErrorMessage,
                Is.EqualTo("Full name is required."));
            Assert.That(v.Validate(new UpdateProfileRequest("Alice", null, "not a url")).Errors.Single().ErrorMessage,
                Is.EqualTo("Invalid URL format."));
        });
    }
}
