using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using ParkEase.ParkingLot.Domain.Enums;
using ParkEase.ParkingLot.Infrastructure.Data;
using ParkEase.ParkingLot.Infrastructure.Migrations;

namespace ParkEase.ParkingLot.Tests;

/// <summary>
/// Guards the AddLotApprovalStatus migration without a database (none is available in unit
/// tests): the operations it emits, and the backfill statement's mapping.
/// </summary>
[TestFixture]
public class ApprovalMigrationTests
{
    private const string MigrationId = "20261102173921_AddLotApprovalStatus";

    private static ParkingLotDbContext ModelOnlyContext() =>
        new(new DbContextOptionsBuilder<ParkingLotDbContext>()
            .UseNpgsql("Host=localhost;Database=unused;Username=x;Password=x",
                o => o.MigrationsAssembly(typeof(ParkingLotDbContext).Assembly.FullName))
            .Options);

    private static IReadOnlyList<MigrationOperation> UpOperations()
    {
        using var ctx = ModelOnlyContext();
        var assembly = ctx.GetService<IMigrationsAssembly>();
        Assert.That(assembly.Migrations.ContainsKey(MigrationId), $"{MigrationId} is not discoverable by EF");
        return assembly
            .CreateMigration(assembly.Migrations[MigrationId], "Npgsql.EntityFrameworkCore.PostgreSQL")
            .UpOperations;
    }

    [Test]
    public void Migration_AddsApprovalStatus_AsANonNullString_DefaultingToPending()
    {
        var column = UpOperations().OfType<AddColumnOperation>().Single(o => o.Name == "approval_status");

        Assert.Multiple(() =>
        {
            Assert.That(column.Table, Is.EqualTo("parking_lots"));
            Assert.That(column.ClrType, Is.EqualTo(typeof(string)));
            Assert.That(column.ColumnType, Is.EqualTo("character varying(20)"));
            Assert.That(column.IsNullable, Is.False);
            Assert.That(column.DefaultValue, Is.EqualTo("Pending"));
        });
    }

    [Test]
    public void Migration_AddsNullableRejectedAt()
    {
        var column = UpOperations().OfType<AddColumnOperation>().Single(o => o.Name == "rejected_at");

        Assert.That(column.IsNullable, Is.True);
        Assert.That(column.ClrType, Is.EqualTo(typeof(DateTime)));
    }

    [Test]
    public void Migration_OnlyTouchesTheApprovalColumns()
    {
        var ops = UpOperations();

        Assert.That(ops.OfType<AddColumnOperation>().Select(o => o.Name),
            Is.EquivalentTo(new[] { "approval_status", "rejected_at" }));
        Assert.That(ops.OfType<DropColumnOperation>(), Is.Empty, "must not drop row_version or any column");
        Assert.That(ops.OfType<AlterColumnOperation>(), Is.Empty, "must not alter existing columns");
    }

    [Test]
    public void Migration_RunsTheBackfillAfterTheColumnsExist()
    {
        var ops = UpOperations();

        var sqlIndex = ops.ToList().FindIndex(o => o is SqlOperation);
        var lastAddIndex = ops.ToList().FindLastIndex(o => o is AddColumnOperation);

        Assert.That(sqlIndex, Is.GreaterThan(lastAddIndex));
        Assert.That(((SqlOperation)ops[sqlIndex]).Sql, Is.EqualTo(AddLotApprovalStatus.BackfillSql));
    }

    [Test]
    public void Backfill_MapsApprovedTrueToApproved_AndFalseToPending()
    {
        var sql = AddLotApprovalStatus.BackfillSql;

        Assert.Multiple(() =>
        {
            Assert.That(sql, Does.StartWith("UPDATE parking_lots SET approval_status ="));
            Assert.That(sql, Does.Contain("CASE WHEN is_approved THEN 'Approved' ELSE 'Pending' END"));
            Assert.That(sql, Does.Not.Contain("WHERE"), "every existing row must be backfilled");
            Assert.That(sql, Does.Not.Contain("Rejected"), "nothing was ever rejected before this migration");
        });

        // The two literals must be exactly what the enum stores as strings.
        Assert.That(new[] { ApprovalStatus.Approved.ToString(), ApprovalStatus.Pending.ToString() },
            Is.EqualTo(new[] { "Approved", "Pending" }));
    }

    [Test]
    public void Model_StoresApprovalStatusAsAString_AndKeepsIsApprovedColumn()
    {
        using var ctx = ModelOnlyContext();
        var entity = ctx.Model.FindEntityType(typeof(Domain.Entities.ParkingLotEntity))!;

        var status = entity.FindProperty(nameof(Domain.Entities.ParkingLotEntity.ApprovalStatus))!;
        Assert.Multiple(() =>
        {
            Assert.That(status.GetColumnName(), Is.EqualTo("approval_status"));
            Assert.That(status.GetProviderClrType(), Is.EqualTo(typeof(string)));
            Assert.That(status.GetMaxLength(), Is.EqualTo(20));
            Assert.That(entity.FindProperty(nameof(Domain.Entities.ParkingLotEntity.IsApproved))!.GetColumnName(),
                Is.EqualTo("is_approved"));
            Assert.That(entity.FindProperty(nameof(Domain.Entities.ParkingLotEntity.RejectedAt))!.GetColumnName(),
                Is.EqualTo("rejected_at"));
        });
    }

    [Test]
    public void ExistingMigrations_AreStillDiscoverable()
    {
        using var ctx = ModelOnlyContext();
        var ids = ctx.GetService<IMigrationsAssembly>().Migrations.Keys.ToList();

        Assert.That(ids, Does.Contain("20260424204923_InitialCreate"));
        Assert.That(ids.Last(), Is.EqualTo(MigrationId), "the new migration must sort last");
    }
}
