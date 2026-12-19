using System;
using System.Threading;
using System.Threading.Tasks;
using BookDB.Data.DbContexts;
using Microsoft.EntityFrameworkCore;

namespace BookDB.Data;

/// <summary>
/// Runs a unit of work in one transaction that the retrying execution strategy of PostgreSQL and MySQL can re-run as
/// a whole: a transaction begun outside the strategy throws there, and only there. On a transient failure the work
/// runs again from the start, over a database the rollback left untouched, so the change tracker is cleared for each
/// attempt. Any other failure is not retried, and propagates with the transaction rolled back.
/// </summary>
public static class RetriableTransactionExtensions
{
    public static async Task<TResult> InTransactionAsync<TResult>(
        this IDbContextFactory<BookDbContext> factory, Func<BookDbContext, Task<TResult>> work, CancellationToken cancellationToken)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        var strategy = db.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            db.ChangeTracker.Clear();
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            var result = await work(db);
            await transaction.CommitAsync(cancellationToken);
            return result;
        });
    }

    public static Task InTransactionAsync(
        this IDbContextFactory<BookDbContext> factory, Func<BookDbContext, Task> work, CancellationToken cancellationToken) =>
        factory.InTransactionAsync(async db => { await work(db); return 0; }, cancellationToken);
}
