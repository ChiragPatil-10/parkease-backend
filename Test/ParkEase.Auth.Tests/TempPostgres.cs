using Npgsql;

namespace ParkEase.Auth.Tests;

/// <summary>
/// Runs a test on an empty throw-away PostgreSQL database. Needs PARKEASE_TEST_POSTGRES, a connection string whose
/// user may create databases; without it the test is skipped. Only the database created here is ever dropped.
/// </summary>
internal static class TempPostgres
{
    public static async Task RunAsync(Func<string, Task> test)
    {
        var admin = Environment.GetEnvironmentVariable("PARKEASE_TEST_POSTGRES");
        if (string.IsNullOrWhiteSpace(admin))
            Assert.Ignore("Set PARKEASE_TEST_POSTGRES to run this test against a real PostgreSQL server.");

        var name    = "parkease_migtest_" + Guid.NewGuid().ToString("N")[..12];
        var adminCs = new NpgsqlConnectionStringBuilder(admin) { Database = "postgres" }.ConnectionString;

        await ExecuteAsync(adminCs, $"create database \"{name}\"");
        try
        {
            await test(new NpgsqlConnectionStringBuilder(admin) { Database = name }.ConnectionString);
        }
        finally
        {
            NpgsqlConnection.ClearAllPools();
            await ExecuteAsync(adminCs, $"drop database if exists \"{name}\" with (force)");
        }
    }

    private static async Task ExecuteAsync(string cs, string sql)
    {
        await using var conn = new NpgsqlConnection(cs);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(sql, conn);
        await cmd.ExecuteNonQueryAsync();
    }
}
