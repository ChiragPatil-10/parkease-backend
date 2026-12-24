using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;
using ParkEase.Auth.Domain.Entities;
using ParkEase.Auth.Domain.Enums;
using ParkEase.Auth.Infrastructure.Data;
using ParkEase.Auth.Infrastructure.Data.Repositories;

namespace ParkEase.Auth.Tests.Unit;

/// <summary>Two registrations with the same email at once: the loser gets a conflict (409), not a server error (BE-013).</summary>
[TestFixture]
public class DuplicateEmailRaceTests
{
    /// <summary>Fails the save the way Npgsql reports a unique violation, before any connection is opened.</summary>
    private sealed class UniqueViolation(string constraint) : SaveChangesInterceptor
    {
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken ct = default)
            => throw new DbUpdateException("save failed", new PostgresException(
                "duplicate key", "ERROR", "ERROR", PostgresErrorCodes.UniqueViolation, constraintName: constraint));
    }

    private static AuthDbContext Context(string constraint) =>
        new(new DbContextOptionsBuilder<AuthDbContext>()
            .UseNpgsql("Host=localhost;Database=unused;Username=x;Password=x")
            .AddInterceptors(new UniqueViolation(constraint))
            .Options);

    private static User NewUser() => User.Create("Dee Driver", "dee@example.test", "hash", UserRole.Driver);

    [Test]
    public void LosingTheRace_IsAConflict_WithTheUsualMessage()
    {
        using var db = Context("ix_users_email");

        var ex = Assert.ThrowsAsync<InvalidOperationException>(() => new UserRepository(db).AddAsync(NewUser()))!;

        Assert.That(ex.Message, Is.EqualTo("Email 'dee@example.test' is already registered."));
    }

    [Test]
    public void TheIndexName_IsTheOneInTheModel()
    {
        using var db = Context("");

        Assert.That(db.Model.FindEntityType(typeof(User))!.GetIndexes().Where(i => i.IsUnique)
            .Select(i => i.GetDatabaseName()), Does.Contain("ix_users_email"));
    }

    [Test]
    public void AnotherDatabaseError_IsNotHidden()
    {
        using var db = Context("some_other_index");

        Assert.ThrowsAsync<DbUpdateException>(() => new UserRepository(db).AddAsync(NewUser()));
    }
}
