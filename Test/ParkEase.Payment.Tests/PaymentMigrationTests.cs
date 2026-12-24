using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Npgsql;
using ParkEase.Payment.Infrastructure.Persistence;

namespace ParkEase.Payment.Tests;

/// <summary>
/// Guards the Payment migrations.
///   * The first test needs no database. (Whether the model snapshot is in sync is checked by scripts/Test-Migrations.ps1,\r\n///     which runs `dotnet ef migrations has-pending-model-changes`.)
///   * The other two need a PostgreSQL server: set PARKEASE_TEST_POSTGRES to a connection string whose
///     user may CREATE DATABASE (for example "Host=localhost;Username=postgres;Password=...").
///     They create a throw-away database, never touch another one, and drop it afterwards.
///     Without the variable they are skipped.
/// </summary>
[TestFixture]
public class PaymentMigrationTests
{
    private const string EnvVar = "PARKEASE_TEST_POSTGRES";

    // The migration that added ix_payments_gateway_order_id. Existing dev databases already have it applied.
    private const string IndexMigration = "20260730090511_AddGatewayOrderIdIndex";

    private static PaymentDbContext ModelOnlyContext() =>
        new(new DbContextOptionsBuilder<PaymentDbContext>()
            .UseNpgsql("Host=localhost;Database=unused;Username=x;Password=x",
                o => o.MigrationsAssembly(typeof(PaymentDbContext).Assembly.FullName))
            .Options);

    [Test]
    public void NoTwoMigrations_CreateTheSameIndex()
    {
        using var ctx = ModelOnlyContext();
        var assembly = ctx.GetService<IMigrationsAssembly>();
        var live = new HashSet<string>();
        var duplicates = new List<string>();

        foreach (var (id, type) in assembly.Migrations.OrderBy(m => m.Key))
        {
            var migration = assembly.CreateMigration(type, "Npgsql.EntityFrameworkCore.PostgreSQL");
            foreach (var op in migration.UpOperations)
            {
                switch (op)
                {
                    case CreateIndexOperation create when !live.Add($"{create.Table}.{create.Name}"):
                        duplicates.Add($"{id} creates {create.Table}.{create.Name} a second time");
                        break;
                    case DropIndexOperation drop:
                        live.Remove($"{drop.Table}.{drop.Name}");
                        break;
                    case DropTableOperation dropTable:
                        live.RemoveWhere(i => i.StartsWith(dropTable.Name + ".", StringComparison.Ordinal));
                        break;
                }
            }
        }

        Assert.That(duplicates, Is.Empty, string.Join("\n", duplicates));
    }

    // ── Real PostgreSQL ──────────────────────────────────────────────────────

    private static string? AdminConnection => Environment.GetEnvironmentVariable(EnvVar);

    internal static async Task WithTempDatabase(Func<string, Task> test)
    {
        var admin = AdminConnection;
        if (string.IsNullOrWhiteSpace(admin))
            Assert.Ignore($"Set {EnvVar} to run migrations against a real PostgreSQL server.");

        var name = "parkease_migtest_" + Guid.NewGuid().ToString("N")[..12];
        var adminBuilder = new NpgsqlConnectionStringBuilder(admin) { Database = "postgres" };
        var testBuilder  = new NpgsqlConnectionStringBuilder(admin) { Database = name };

        await using (var conn = new NpgsqlConnection(adminBuilder.ConnectionString))
        {
            await conn.OpenAsync();
            await using var create = new NpgsqlCommand($"create database \"{name}\"", conn);
            await create.ExecuteNonQueryAsync();
        }

        try
        {
            await test(testBuilder.ConnectionString);
        }
        finally
        {
            NpgsqlConnection.ClearAllPools();
            await using var conn = new NpgsqlConnection(adminBuilder.ConnectionString);
            await conn.OpenAsync();
            // Only ever drops the database created above.
            await using var drop = new NpgsqlCommand($"drop database if exists \"{name}\" with (force)", conn);
            await drop.ExecuteNonQueryAsync();
        }
    }

    private static PaymentDbContext Context(string connectionString) =>
        new(new DbContextOptionsBuilder<PaymentDbContext>()
            .UseNpgsql(connectionString,
                o => o.MigrationsAssembly(typeof(PaymentDbContext).Assembly.FullName))
            .Options);

    private static async Task<List<string>> Strings(string connectionString, string sql)
    {
        await using var conn = new NpgsqlConnection(connectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(sql, conn);
        await using var reader = await cmd.ExecuteReaderAsync();
        var rows = new List<string>();
        while (await reader.ReadAsync()) rows.Add(reader.GetString(0));
        return rows;
    }

    private static async Task AssertCurrentSchema(string connectionString, PaymentDbContext ctx)
    {
        var columns = await Strings(connectionString,
            "select column_name from information_schema.columns where table_name='payments'");
        var indexes = await Strings(connectionString,
            "select indexname from pg_indexes where tablename='payments'");
        var applied = await Strings(connectionString,
            "select \"MigrationId\" from \"__EFMigrationsHistory\" order by 1");

        Assert.Multiple(() =>
        {
            Assert.That(columns, Is.SupersetOf(new[] { "razorpay_payment_id", "paid_at", "refund_id" }));
            Assert.That(indexes, Is.SupersetOf(new[]
                { "ix_payments_booking_id", "ix_payments_driver_id", "ix_payments_gateway_order_id" }));
            Assert.That(indexes.Count(i => i == "ix_payments_gateway_order_id"), Is.EqualTo(1));
            Assert.That(applied, Is.EqualTo(ctx.Database.GetMigrations().OrderBy(m => m).ToList()));
            Assert.That(ctx.Database.GetPendingMigrations(), Is.Empty);
        });
    }

    [Test]
    public Task AllMigrations_ApplyToAnEmptyDatabase() =>
        WithTempDatabase(async cs =>
        {
            await using var ctx = Context(cs);
            await ctx.Database.MigrateAsync();
            await AssertCurrentSchema(cs, ctx);
        });

    [Test]
    public Task AMigrationThatIsPending_AppliesToADatabaseAlreadyAtThePreviousMigration_AndKeepsItsData() =>
        WithTempDatabase(async cs =>
        {
            await using var ctx = Context(cs);

            // The state of an existing dev database: everything up to the index migration applied...
            await ctx.GetService<IMigrator>().MigrateAsync(IndexMigration);

            // ...with legacy payments in it.
            await using (var conn = new NpgsqlConnection(cs))
            {
                await conn.OpenAsync();
                await using var insert = new NpgsqlCommand(
                    "insert into payments (payment_id, booking_id, driver_id, amount, status, gateway_order_id, \"XMin\") " +
                    "values (gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), 20, 'Held', 'order_legacy', 0)", conn);
                await insert.ExecuteNonQueryAsync();
            }

            await ctx.Database.MigrateAsync();

            await AssertCurrentSchema(cs, ctx);
            var legacy = await Strings(cs,
                "select status || '/' || coalesce(razorpay_payment_id, 'null') from payments where gateway_order_id = 'order_legacy'");
            Assert.That(legacy, Is.EqualTo(new[] { "Held/null" }), "existing rows must be untouched");
        });
}
