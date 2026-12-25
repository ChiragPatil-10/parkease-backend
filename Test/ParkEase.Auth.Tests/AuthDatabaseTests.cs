using MassTransit;
using MassTransit.EntityFrameworkCoreIntegration;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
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
using ParkEase.Auth.Infrastructure.Events;
using ParkEase.Auth.Infrastructure.Options;
using ParkEase.Auth.Infrastructure.Services;

namespace ParkEase.Auth.Tests;

/// <summary>
/// What only a real PostgreSQL can show: transactions, the outbox, concurrency and the migration of existing rows.
/// </summary>
[TestFixture]
public class AuthDatabaseTests
{
    private const string Password = "Driver@123";

    private static Task Run(Func<ServiceProvider, Task> test, string? upTo = null) => TempPostgres.RunAsync(async cs =>
    {
        await using var provider = new ServiceCollection()
            .AddLogging()
            .AddDbContext<AuthDbContext>(o => o.UseNpgsql(cs))
            .AddScoped<IUserRepository, UserRepository>()
            .AddScoped<IRefreshTokenRepository, RefreshTokenRepository>()
            .AddScoped<IManagerApplicationRepository, ManagerApplicationRepository>()
            .AddScoped<IPasswordHasher, PasswordHasher>()
            .AddSingleton<ITokenService>(new TokenService(Options.Create(new JwtOptions { Secret = new string('k', 48) })))
            .AddScoped(_ => Mock.Of<IGoogleOAuthService>())
            .AddScoped<IEventPublisher, RabbitMqEventPublisher>()
            .AddScoped<IUnitOfWork, UnitOfWork>()
            .AddScoped<ILoginThrottle, LoginThrottle>()
            .AddSingleton(new LoginProtectionSettings { MaxFailures = 3 })
            .AddScoped<AuthService>()
            .AddMassTransitTestHarness(x => x.AddAuthOutbox()) // the bus is never started: events stay visible in the table
            .BuildServiceProvider(true);

        await With(provider, async (AuthDbContext db) => await db.GetService<IMigrator>().MigrateAsync(upTo));
        await test(provider);
    });

    /// <summary>One request.</summary>
    private static async Task<TResult> With<T, TResult>(ServiceProvider provider, Func<T, Task<TResult>> work) where T : notnull
    {
        await using var scope = provider.CreateAsyncScope();
        return await work(scope.ServiceProvider.GetRequiredService<T>());
    }

    private static Task With<T>(ServiceProvider provider, Func<T, Task> work) where T : notnull
        => With<T, bool>(provider, async t => { await work(t); return true; });

    private static Task<AuthResponse> Register(ServiceProvider p) => With(p, (AuthService a) =>
        a.RegisterDriverAsync(new RegisterDriverRequest("Test Driver", "driver@example.test", Password, "9876543210")));

    private static Task<AuthResponse> Login(ServiceProvider p, string password) => With(p, (AuthService a) =>
        a.LoginAsync(new LoginRequest("driver@example.test", password)));

    [Test]
    public Task Registering_StoresTheUserAndTheWelcomeEvent() => Run(async p =>
    {
        await Register(p);

        await With(p, async (AuthDbContext db) =>
        {
            Assert.That(await db.Users.CountAsync(), Is.EqualTo(1));
            Assert.That((await db.Set<OutboxMessage>().SingleAsync()).MessageType, Does.Contain("UserRegisteredEvent"));
        });
    });

    [Test]
    public Task AManagerRegistration_ThatFailsHalfway_LeavesNothingBehind() => Run(async p =>
    {
        // The business name is refused by ManagerApplication.Create, after the user and the event were saved.
        Assert.CatchAsync(() => With(p, (AuthService a) => a.RegisterManagerAsync(new RegisterManagerRequest(
            "Test Manager", "manager@example.test", Password, "9876543210", " ", "Address 1"))));

        await With(p, async (AuthDbContext db) =>
        {
            Assert.That(await db.Users.CountAsync(), Is.Zero);
            Assert.That(await db.Set<OutboxMessage>().CountAsync(), Is.Zero);
        });
    });

    [Test]
    public Task TwoRequestsExchangingTheSameToken_BothWork() => Run(async p =>
    {
        var token = (await Register(p)).RefreshToken!;

        var results = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ =>
            With(p, (AuthService a) => a.RefreshTokenAsync(token))));

        Assert.That(results.Select(r => r.RefreshToken).Distinct().Count(), Is.EqualTo(5));
        await With(p, async (AuthDbContext db) =>
            Assert.That(await db.RefreshTokens.Select(t => t.FamilyId).Distinct().CountAsync(), Is.EqualTo(1), "one session"));
    });

    [Test]
    public Task TooManyWrongPasswords_BlockTheEmail_EvenWithTheRightOne_AndTheSameForUnknownEmails() => Run(async p =>
    {
        await Register(p);
        for (var i = 0; i < 3; i++)
            Assert.ThrowsAsync<UnauthorizedAccessException>(() => Login(p, "wrong"));

        var blocked = Assert.ThrowsAsync<TooManyLoginAttemptsException>(() => Login(p, Password))!;
        Assert.That(blocked.RetryAfter, Is.GreaterThan(TimeSpan.FromMinutes(14)).And.LessThanOrEqualTo(TimeSpan.FromMinutes(15)));

        Task<AuthResponse> Unknown() => With(p, (AuthService a) => a.LoginAsync(new LoginRequest("nobody@example.test", "x")));
        for (var i = 0; i < 3; i++)
            Assert.ThrowsAsync<UnauthorizedAccessException>(Unknown);
        Assert.ThrowsAsync<TooManyLoginAttemptsException>(Unknown);

        await With(p, (ILoginThrottle t) => t.ClearAsync("driver@example.test"));
        Assert.That((await Login(p, Password)).AccessToken, Is.Not.Empty);
    });

    [Test]
    public Task ASuccessfulLogin_ResetsTheCount() => Run(async p =>
    {
        await Register(p);
        for (var round = 0; round < 3; round++)
        {
            Assert.ThrowsAsync<UnauthorizedAccessException>(() => Login(p, "wrong"));
            Assert.ThrowsAsync<UnauthorizedAccessException>(() => Login(p, "wrong"));
            await Login(p, Password);
        }
    });

    [Test]
    public Task TheMigration_KeepsExistingTokens_EachAsItsOwnSession() => Run(async p =>
    {
        await With(p, async (AuthDbContext db) =>
        {
            var user = User.Create("Old", "old@example.test", "hash", UserRole.Driver);
            db.Users.Add(user);
            await db.SaveChangesAsync();
            foreach (var hash in new[] { "a", "b" })
                await db.Database.ExecuteSqlInterpolatedAsync(
                    $"INSERT INTO refresh_tokens (token_id, user_id, token_hash, expires_at, is_revoked, created_at, \"UpdatedAt\") VALUES ({Guid.NewGuid()}, {user.UserId}, {hash}, now() + interval '1 day', false, now(), now())");

            await db.Database.MigrateAsync();

            var tokens = await db.RefreshTokens.ToListAsync();
            Assert.That(tokens, Has.Count.EqualTo(2));
            Assert.That(tokens.All(t => t.FamilyId == t.TokenId), Is.True);
        });
    }, upTo: "20261114090000_AddPasswordResetTokens");
}
