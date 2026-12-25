using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MassTransit;
using Moq;
using ParkEase.Auth.API.Controllers;
using ParkEase.Auth.API.Middleware;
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
using ParkEase.Auth.Infrastructure.Events;
using ParkEase.Auth.Infrastructure.Options;
using ParkEase.Auth.Infrastructure.Services;

namespace ParkEase.Auth.Tests.Unit;

/// <summary>Forgot and reset password with the real repositories (EF in-memory).</summary>
[TestFixture]
public class PasswordResetTests
{
    private sealed class RecordingPublisher : IEventPublisher
    {
        public List<IDomainEvent> Events { get; } = new();

        public Task PublishAsync<T>(T domainEvent, CancellationToken ct = default) where T : IDomainEvent
        {
            Events.Add(domainEvent);
            return Task.CompletedTask;
        }
    }

    private const string OldPassword = "OldPass1";
    private const string NewPassword = "NewPass1";

    private AuthDbContext      _db        = null!;
    private RecordingPublisher _publisher = null!;
    private TokenService       _tokens    = null!;
    private PasswordHasher     _hasher    = null!;
    private PasswordResetService _sut     = null!;
    private RefreshTokenRepository _refreshRepo = null!;

    [SetUp]
    public void SetUp()
    {
        _db = new AuthDbContext(new DbContextOptionsBuilder<AuthDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        _publisher = new RecordingPublisher();
        _hasher    = new PasswordHasher();
        _tokens    = new TokenService(Options.Create(new JwtOptions
        {
            Secret                   = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48)),
            AccessTokenExpiryMinutes = 60,
            RefreshTokenExpiryDays   = 30
        }));
        _refreshRepo = new RefreshTokenRepository(_db);
        _sut = new PasswordResetService(
            new UserRepository(_db), new PasswordResetTokenRepository(_db), _refreshRepo,
            _hasher, _tokens, _publisher, new PasswordResetSettings(), new NoTransaction(), Mock.Of<ILoginThrottle>());
    }

    [TearDown] public void TearDown() => _db.Dispose();

    private async Task<User> AddAsync(User u)
    {
        _db.Users.Add(u);
        await _db.SaveChangesAsync();
        return u;
    }

    private Task<User> AddDriverAsync(string email = "alice@example.test")
        => AddAsync(User.Create("Alice", email, _hasher.Hash(OldPassword), UserRole.Driver));

    private PasswordResetRequestedEvent LastResetEvent()
        => _publisher.Events.OfType<PasswordResetRequestedEvent>().Last();

    // ── forgot password ──────────────────────────────────────────────────────

    [Test]
    public async Task Forgot_ActiveUser_StoresOnlyTheHash_AndPublishesTheRawToken()
    {
        var user = await AddDriverAsync();

        await _sut.ForgotPasswordAsync("  Alice@Example.test ");

        var row = await _db.PasswordResetTokens.SingleAsync();
        var evt = LastResetEvent();
        Assert.Multiple(() =>
        {
            Assert.That(row.UserId, Is.EqualTo(user.UserId));
            Assert.That(evt.UserId, Is.EqualTo(user.UserId));
            Assert.That(evt.Email, Is.EqualTo("alice@example.test"));
            Assert.That(evt.ResetToken, Has.Length.EqualTo(43));                       // 32 bytes, base64url, no padding
            Assert.That(evt.ResetToken, Does.Match("^[A-Za-z0-9_-]+$"));
            Assert.That(row.TokenHash, Is.EqualTo(_tokens.HashToken(evt.ResetToken)));
            Assert.That(row.TokenHash, Is.Not.EqualTo(evt.ResetToken));
            Assert.That(row.TokenHash, Does.Not.Contain(evt.ResetToken));
            Assert.That(row.UsedAt, Is.Null);
            Assert.That(row.ExpiresAt - row.CreatedAt, Is.EqualTo(TimeSpan.FromMinutes(30)));
            Assert.That(evt.ExpiresAtUtc, Is.EqualTo(row.ExpiresAt));
        });
    }

    [Test]
    public async Task Forgot_GivesNothingToUnknownSuspendedPendingManagerAndOAuthAccounts()
    {
        var suspended = await AddDriverAsync("suspended@example.test");
        suspended.Deactivate();
        await AddAsync(User.CreatePendingManager("Pat", "pending@example.test", _hasher.Hash(OldPassword)));
        await AddAsync(User.CreateOAuth("Olly", "oauth@example.test", "google", "g-1"));
        await _db.SaveChangesAsync();

        foreach (var email in new[] { "nobody@example.test", "suspended@example.test", "pending@example.test", "oauth@example.test" })
            Assert.DoesNotThrowAsync(() => _sut.ForgotPasswordAsync(email), email);

        Assert.That(await _db.PasswordResetTokens.CountAsync(), Is.Zero);
        Assert.That(_publisher.Events, Is.Empty);
    }

    [Test]
    public async Task Forgot_AtMostThreePerHour_ExtraRequestsDoNothing()
    {
        await AddDriverAsync();

        for (var i = 0; i < 5; i++)
            await _sut.ForgotPasswordAsync("alice@example.test");

        Assert.That(await _db.PasswordResetTokens.CountAsync(), Is.EqualTo(3));
        Assert.That(_publisher.Events.OfType<PasswordResetRequestedEvent>().Count(), Is.EqualTo(3));
    }

    [Test]
    public async Task Forgot_NewRequest_InvalidatesOlderUnusedTokens()
    {
        await AddDriverAsync();

        await _sut.ForgotPasswordAsync("alice@example.test");
        var first = LastResetEvent().ResetToken;
        await _sut.ForgotPasswordAsync("alice@example.test");
        var second = LastResetEvent().ResetToken;

        Assert.ThrowsAsync<InvalidPasswordResetTokenException>(() => _sut.ResetPasswordAsync(first, NewPassword));
        Assert.DoesNotThrowAsync(() => _sut.ResetPasswordAsync(second, NewPassword));
    }

    [Test]
    public async Task Forgot_DeletesRowsThatExpiredMoreThanADayAgo()
    {
        var user = await AddDriverAsync();
        var old = PasswordResetToken.Create(user.UserId, "old-hash", DateTime.UtcNow.AddDays(-3), TimeSpan.FromMinutes(30));
        _db.PasswordResetTokens.Add(old);
        await _db.SaveChangesAsync();

        await _sut.ForgotPasswordAsync("alice@example.test");

        var rows = await _db.PasswordResetTokens.ToListAsync();
        Assert.That(rows.Select(r => r.TokenHash), Does.Not.Contain("old-hash"));
        Assert.That(rows, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task EventToString_NeverShowsTheToken()
    {
        await AddDriverAsync();
        await _sut.ForgotPasswordAsync("alice@example.test");
        var evt = LastResetEvent();

        Assert.That(evt.ToString(), Does.Not.Contain(evt.ResetToken));
    }

    // ── reset password ───────────────────────────────────────────────────────

    [Test]
    public async Task Reset_ValidToken_ChangesPassword_RevokesRefreshTokens_AndSendsTheChangedEmailEvent()
    {
        var user = await AddDriverAsync();
        await _refreshRepo.AddAsync(RefreshToken.Create(user.UserId, "r1", DateTime.UtcNow.AddDays(5)));
        await _refreshRepo.AddAsync(RefreshToken.Create(user.UserId, "r2", DateTime.UtcNow.AddDays(5)));
        await _sut.ForgotPasswordAsync("alice@example.test");
        var raw = LastResetEvent().ResetToken;

        await _sut.ResetPasswordAsync(raw, NewPassword);

        var stored = await _db.Users.SingleAsync();
        Assert.Multiple(() =>
        {
            Assert.That(_hasher.Verify(NewPassword, stored.PasswordHash!), Is.True);
            Assert.That(_hasher.Verify(OldPassword, stored.PasswordHash!), Is.False);
            Assert.That(_db.RefreshTokens.All(t => t.IsRevoked), Is.True);
            Assert.That(_db.PasswordResetTokens.Single().UsedAt, Is.Not.Null);
            Assert.That(_publisher.Events.OfType<PasswordChangedEvent>().Single().UserId, Is.EqualTo(user.UserId));
        });
    }

    [Test]
    public async Task Reset_TokenWorksOnlyOnce()
    {
        await AddDriverAsync();
        await _sut.ForgotPasswordAsync("alice@example.test");
        var raw = LastResetEvent().ResetToken;

        await _sut.ResetPasswordAsync(raw, NewPassword);

        Assert.ThrowsAsync<InvalidPasswordResetTokenException>(() => _sut.ResetPasswordAsync(raw, "Another1x"));
    }

    [Test]
    public async Task Reset_ExpiredUsedUnknownAndMalformedTokens_AllGiveTheSameError()
    {
        var user = await AddDriverAsync();
        var expiredRaw = PasswordResetService.GenerateRawToken();
        var usedRaw    = PasswordResetService.GenerateRawToken();
        var past       = DateTime.UtcNow.AddHours(-2);
        _db.PasswordResetTokens.Add(PasswordResetToken.Create(user.UserId, _tokens.HashToken(expiredRaw), past, TimeSpan.FromMinutes(30)));
        var used = PasswordResetToken.Create(user.UserId, _tokens.HashToken(usedRaw), DateTime.UtcNow, TimeSpan.FromMinutes(30));
        used.MarkUsed(DateTime.UtcNow);
        _db.PasswordResetTokens.Add(used);
        await _db.SaveChangesAsync();

        var messages = new List<string>();
        foreach (var token in new[] { expiredRaw, usedRaw, PasswordResetService.GenerateRawToken(), "not a token !!", new string('x', 5000) })
        {
            var ex = Assert.ThrowsAsync<InvalidPasswordResetTokenException>(() => _sut.ResetPasswordAsync(token, NewPassword));
            messages.Add(ex!.Message);
        }

        Assert.That(messages.Distinct().Single(), Is.EqualTo("This reset link is invalid or has expired."));
    }

    [Test]
    public async Task Reset_UserSuspendedAfterRequest_IsRejected()
    {
        var user = await AddDriverAsync();
        await _sut.ForgotPasswordAsync("alice@example.test");
        var raw = LastResetEvent().ResetToken;
        user.Deactivate();
        await _db.SaveChangesAsync();

        Assert.ThrowsAsync<InvalidPasswordResetTokenException>(() => _sut.ResetPasswordAsync(raw, NewPassword));
    }

    [Test]
    public async Task InvalidToken_BecomesHttp400_WithTheGenericMessage()
    {
        var middleware = new ExceptionHandlingMiddleware(
            _ => throw new InvalidPasswordResetTokenException(), NullLogger<ExceptionHandlingMiddleware>.Instance);
        var ctx = new DefaultHttpContext();
        ctx.Response.Body = new MemoryStream();

        await middleware.InvokeAsync(ctx);

        ctx.Response.Body.Position = 0;
        using var body = await JsonDocument.ParseAsync(ctx.Response.Body);
        Assert.That(ctx.Response.StatusCode, Is.EqualTo(400));
        Assert.That(body.RootElement.GetProperty("message").GetString(), Is.EqualTo("This reset link is invalid or has expired."));
    }

    // ── validators ───────────────────────────────────────────────────────────

    [TestCase("short1A", "New password must be at least 8 characters.")]
    [TestCase("alllowercase1", "Password must contain uppercase, lowercase, and a digit.")]
    [TestCase("", "New password is required.")]
    public void ResetValidator_WeakPassword_UsesTheChangePasswordMessages(string password, string message)
    {
        var result = new ResetPasswordRequestValidator().Validate(new ResetPasswordRequest("tok", password));

        Assert.That(result.Errors.Select(e => e.ErrorMessage), Does.Contain(message));
    }

    [Test]
    public void ResetValidator_AcceptsAStrongPassword_AndRequiresAToken()
    {
        var validator = new ResetPasswordRequestValidator();

        Assert.That(validator.Validate(new ResetPasswordRequest("tok", NewPassword)).IsValid, Is.True);
        Assert.That(validator.Validate(new ResetPasswordRequest("", NewPassword)).Errors.Single().ErrorMessage, Is.EqualTo("Token is required."));
    }

    [TestCase("", "Email is required.")]
    [TestCase("not-an-email", "A valid email address is required.")]
    public void ForgotValidator_RequiresAValidEmail(string email, string message)
    {
        var result = new ForgotPasswordRequestValidator().Validate(new ForgotPasswordRequest(email));

        Assert.That(result.Errors.Single().ErrorMessage, Is.EqualTo(message));
    }

    // ── controller: one response for everyone ────────────────────────────────

    [Test]
    public async Task ForgotPasswordEndpoint_ReturnsTheSame200AndMessage_ForEveryEmail()
    {
        var controller = new AuthController(Mock.Of<IAuthService>(), _sut, TestCookie.Default);
        await AddDriverAsync();

        var known   = (OkObjectResult)await controller.ForgotPassword(new ForgotPasswordRequest("alice@example.test"), default);
        var unknown = (OkObjectResult)await controller.ForgotPassword(new ForgotPasswordRequest("nobody@example.test"), default);

        Assert.Multiple(() =>
        {
            Assert.That(known.StatusCode, Is.EqualTo(200));
            Assert.That(unknown.StatusCode, Is.EqualTo(200));
            Assert.That(JsonSerializer.Serialize(known.Value), Is.EqualTo(JsonSerializer.Serialize(unknown.Value)));
            Assert.That(JsonSerializer.Serialize(known.Value),
                Does.Contain("If an account exists for this email, a reset link has been sent."));
        });
    }

    // ── logging: the raw token never reaches a log ───────────────────────────

    private sealed class CapturingLogger : ILogger<RabbitMqEventPublisher>
    {
        public List<string> Entries { get; } = new();

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            // Everything a sink could read: the formatted text, every structured value, the exception.
            var parts = new List<string> { formatter(state, exception) };
            if (state is IEnumerable<KeyValuePair<string, object?>> pairs)
                parts.AddRange(pairs.Select(p => $"{p.Key}={p.Value}"));
            if (exception is not null)
                parts.Add(exception.ToString());
            Entries.Add(string.Join(" | ", parts));
        }
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Publisher_NeverLogsTheRawToken_OnSuccessOrFailure(bool publishFails)
    {
        var evt = new PasswordResetRequestedEvent(
            Guid.NewGuid(), "alice@example.test", "Alice", PasswordResetService.GenerateRawToken(),
            DateTime.UtcNow.AddMinutes(30), DateTime.UtcNow);
        var endpoint = new Mock<IPublishEndpoint>();
        if (publishFails)
            endpoint.Setup(e => e.Publish(It.IsAny<PasswordResetRequestedEvent>(), It.IsAny<CancellationToken>()))
                    .ThrowsAsync(new InvalidOperationException("broker down"));
        var logger = new CapturingLogger();

        await new RabbitMqEventPublisher(endpoint.Object, _db, logger).PublishAsync(evt);

        Assert.That(logger.Entries, Is.Not.Empty);
        Assert.That(logger.Entries, Has.None.Contain(evt.ResetToken));
        if (!publishFails)
            Assert.That(logger.Entries.Single(), Does.Contain("PasswordResetRequestedEvent"));
    }

    [Test]
    public async Task Publisher_NeverLogsPersonalData()
    {
        var evt = new PasswordChangedEvent(Guid.NewGuid(), "alice@example.test", "Alice", DateTime.UtcNow);
        var logger = new CapturingLogger();

        await new RabbitMqEventPublisher(Mock.Of<IPublishEndpoint>(), _db, logger).PublishAsync(evt);

        Assert.That(logger.Entries.Single(), Does.Contain(nameof(PasswordChangedEvent)).And.Not.Contains("alice@example.test"));
    }
}
