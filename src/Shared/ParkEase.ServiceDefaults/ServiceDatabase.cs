using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace ParkEase.ServiceDefaults;

public static class ServiceDatabase
{
    /// <summary>
    /// Seven services share one PostgreSQL server, whose default limit is 100 connections, while one Npgsql pool
    /// may open 100 by itself. 7 x 12 stays below it. Change it with Database:MaxPoolSize.
    /// </summary>
    public const int DefaultMaxPoolSize = 12;

    /// <summary>ConnectionStrings:DefaultConnection, with a pool limit unless the connection string sets its own.</summary>
    public static string ConnectionString(IConfiguration config)
    {
        var configured = config.GetConnectionString("DefaultConnection");
        if (string.IsNullOrWhiteSpace(configured))
            throw new InvalidOperationException("ConnectionStrings:DefaultConnection is missing.");

        var builder = new NpgsqlConnectionStringBuilder(configured);
        var given = new System.Data.Common.DbConnectionStringBuilder { ConnectionString = configured };
        if (!given.ContainsKey("Maximum Pool Size") && !given.ContainsKey("MaxPoolSize"))
            builder.MaxPoolSize = config.GetValue("Database:MaxPoolSize", DefaultMaxPoolSize);
        return builder.ConnectionString;
    }

    /// <summary>
    /// Brings the schema and the code together before the service starts.
    ///   --migrate                    applies the migrations and stops (returns false): the deployment step
    ///   Database:MigrateOnStartup    applies them at every start; the default in Development only
    ///   otherwise                    refuses to start while migrations are missing, so that several
    ///                                instances never change the schema at the same time
    /// A database that is newer than the code is accepted, so the previous version can be started again.
    /// Any failure stops the service.
    /// </summary>
    /// <returns>False when the process was only started to migrate and must exit now.</returns>
    public static async Task<bool> PrepareDatabaseAsync<TContext>(this WebApplication app, string[] args)
        where TContext : DbContext
    {
        var migrateOnly = args.Contains("--migrate", StringComparer.OrdinalIgnoreCase);
        var migrate = migrateOnly ||
                      app.Configuration.GetValue("Database:MigrateOnStartup", app.Environment.IsDevelopment());

        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<TContext>();

        if (migrate)
        {
            await db.Database.MigrateAsync();
            app.Logger.LogInformation("Database migrations are applied.");
            return !migrateOnly;
        }

        var pending = (await db.Database.GetPendingMigrationsAsync()).ToList();
        if (pending.Count > 0)
            throw new InvalidOperationException(
                $"The database is missing {pending.Count} migration(s): {string.Join(", ", pending)}. " +
                "Run this service once with --migrate before starting it.");
        return true;
    }
}
