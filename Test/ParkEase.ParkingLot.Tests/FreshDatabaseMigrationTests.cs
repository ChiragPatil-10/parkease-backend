using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using ParkEase.ParkingLot.Domain.Entities;
using ParkEase.ParkingLot.Infrastructure.Data;
using ParkEase.ParkingLot.Infrastructure.Data.Repositories;
using ParkEase.ParkingLot.Infrastructure.Migrations;

namespace ParkEase.ParkingLot.Tests;

/// <summary>A lot can be saved on a database built only from the migrations (BE-002).</summary>
[TestFixture]
public class FreshDatabaseMigrationTests
{
    [Test]
    public void EveryNotNullColumnWithoutADefault_IsMappedOrDropped()
    {
        using var ctx = TempPostgres.Context("Host=localhost;Database=unused;Username=x;Password=x");
        var assembly = ctx.GetService<IMigrationsAssembly>();
        var required = new HashSet<string>();

        foreach (var (_, type) in assembly.Migrations.OrderBy(m => m.Key))
            foreach (var op in assembly.CreateMigration(type, "Npgsql.EntityFrameworkCore.PostgreSQL").UpOperations)
                switch (op)
                {
                    case CreateTableOperation t:
                        required.UnionWith(t.Columns
                            .Where(c => !c.IsNullable && c.DefaultValue is null && c.DefaultValueSql is null)
                            .Select(c => c.Name));
                        break;
                    case DropColumnOperation d:
                        required.Remove(d.Name);
                        break;
                    case SqlOperation s when s.Sql == DropLegacyRowVersion.DropSql:
                        required.Remove("row_version");
                        break;
                }

        var mapped = ctx.Model.FindEntityType(typeof(ParkingLotEntity))!.GetProperties().Select(p => p.GetColumnName());

        Assert.That(required.Except(mapped), Is.Empty, "an unmapped NOT NULL column makes every insert fail");
    }

    [Test]
    public Task ALot_CanBeSaved_OnAnEmptyDatabase() => TempPostgres.RunAsync(async cs =>
    {
        await using var ctx = TempPostgres.Context(cs);

        var lot = ParkingLotEntity.Create("Fresh Lot", "123 MG Road, Bangalore", "Bangalore", 12.97, 77.59,
            10, 10m, 20m, new TimeOnly(6, 0), new TimeOnly(22, 0), Guid.NewGuid());
        await new ParkingLotRepository(ctx).AddAsync(lot);

        Assert.That(await ctx.ParkingLots.AsNoTracking().CountAsync(), Is.EqualTo(1));
        await ctx.Database.ExecuteSqlRawAsync(DropLegacyRowVersion.DropSql); // already gone: harmless
    });
}
