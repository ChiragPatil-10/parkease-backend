using Microsoft.EntityFrameworkCore;
using Npgsql;
using ParkEase.Booking.Infrastructure.Data;

namespace ParkEase.Booking.Tests;

/// <summary>
/// Runs a test on a throw-away PostgreSQL database built from the migrations. Needs PARKEASE_TEST_POSTGRES, a
/// connection string whose user may create databases; without it the test is skipped. Only the database created
/// here is ever dropped.
/// </summary>
internal static class TempPostgres
{
    private const string EnvVar = "PARKEASE_TEST_POSTGRES";

    // The service sets this first thing in Program.cs, so the tests must see dates the same way.
    static TempPostgres() => AppContext.SetSwitch("Npgsql.EnableLegacyTimestampBehavior", true);

    public static BookingDbContext Context(string connectionString) =>
        new(new DbContextOptionsBuilder<BookingDbContext>()
            .UseNpgsql(connectionString, o => o.MigrationsAssembly(typeof(BookingDbContext).Assembly.FullName))
            .Options);

    public static async Task RunAsync(Func<string, Task> test)
    {
        var admin = Environment.GetEnvironmentVariable(EnvVar);
        if (string.IsNullOrWhiteSpace(admin))
            Assert.Ignore($"Set {EnvVar} to run this test against a real PostgreSQL server.");

        var name    = "parkease_migtest_" + Guid.NewGuid().ToString("N")[..12];
        var adminCs = new NpgsqlConnectionStringBuilder(admin) { Database = "postgres" }.ConnectionString;
        var testCs  = new NpgsqlConnectionStringBuilder(admin) { Database = name }.ConnectionString;

        await ExecuteAsync(adminCs, $"create database \"{name}\"");
        try
        {
            await using (var ctx = Context(testCs))
                await ctx.Database.MigrateAsync();
            await test(testCs);
        }
        finally
        {
            NpgsqlConnection.ClearAllPools();
            await ExecuteAsync(adminCs, $"drop database if exists \"{name}\" with (force)");
        }
    }

    private static async Task ExecuteAsync(string connectionString, string sql)
    {
        await using var conn = new NpgsqlConnection(connectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(sql, conn);
        await cmd.ExecuteNonQueryAsync();
    }
}
