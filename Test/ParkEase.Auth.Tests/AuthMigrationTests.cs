using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Internal;
using ParkEase.Auth.Infrastructure.Data;

namespace ParkEase.Auth.Tests.Unit;

/// <summary>
/// Offline checks (no connection is ever opened): every migration carries its attributes so it
/// really applies at startup, and the model snapshot matches the current entity model.
/// </summary>
[TestFixture]
public class AuthMigrationTests
{
    private static AuthDbContext NewContext()
        => new(new DbContextOptionsBuilder<AuthDbContext>()
            .UseNpgsql("Host=unused;Database=unused;Username=unused;Password=unused").Options);

    [Test]
    public void PasswordResetMigration_IsDiscoveredByEf()
    {
        using var db = NewContext();
        var migrations = db.GetService<IMigrationsAssembly>().Migrations;

        Assert.That(migrations.Keys, Does.Contain("20261114090000_AddPasswordResetTokens"));
    }

    [Test]
    public void ModelSnapshot_MatchesTheCurrentModel()
    {
        using var db = NewContext();
        var snapshot = db.GetService<IMigrationsAssembly>().ModelSnapshot;
        Assert.That(snapshot, Is.Not.Null);

        var snapshotModel = db.GetService<IModelRuntimeInitializer>()
            .Initialize(snapshot!.Model, designTime: true, validationLogger: null);
        var current = db.GetService<IDesignTimeModel>().Model;

        var differ = db.GetService<IMigrationsModelDiffer>();
        var diffs = differ.GetDifferences(snapshotModel.GetRelationalModel(), current.GetRelationalModel());

        Assert.That(diffs, Is.Empty, "The snapshot is out of date with the entity model.");
    }
}
