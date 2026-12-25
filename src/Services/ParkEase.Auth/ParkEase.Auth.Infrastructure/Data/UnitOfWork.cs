using Microsoft.EntityFrameworkCore;
using ParkEase.Auth.Application.Interface;

namespace ParkEase.Auth.Infrastructure.Data;

public sealed class UnitOfWork(AuthDbContext db) : IUnitOfWork
{
    public async Task<T> RunAsync<T>(Func<Task<T>> work, CancellationToken ct = default)
    {
        // The in-memory test database has no transactions.
        if (!db.Database.IsRelational() || db.Database.CurrentTransaction is not null)
            return await work();

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var result = await work();
        await transaction.CommitAsync(ct);
        return result;
    }
}
