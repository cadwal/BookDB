using System;
using System.Data.Common;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace BookDB.Data.Interceptors;

/// <summary>
/// Makes a query marked with <see cref="ForUpdateQueryExtensions.ForUpdate{T}"/> a locking read on PostgreSQL and
/// MySQL/MariaDB, which hold the rows it reads until the transaction ends. EF Core has no locking hint of its own.
/// SQLite registers none: its transaction takes the write lock at <c>BEGIN IMMEDIATE</c>.
/// </summary>
public sealed class ForUpdateCommandInterceptor : DbCommandInterceptor
{
    public override InterceptionResult<DbDataReader> ReaderExecuting(
        DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result)
    {
        LockIfMarked(command);
        return base.ReaderExecuting(command, eventData, result);
    }

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
        CancellationToken cancellationToken = default)
    {
        LockIfMarked(command);
        return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
    }

    private static void LockIfMarked(DbCommand command)
    {
        if (IsMarked(command.CommandText))
            command.CommandText = command.CommandText.TrimEnd().TrimEnd(';') + " FOR UPDATE";
    }

    // EF writes each of a query's tags as an SQL comment line before the query, in the order they were added.
    private static bool IsMarked(string commandText)
    {
        foreach (var line in commandText.Split('\n'))
        {
            var trimmed = line.TrimEnd('\r');
            if (trimmed == ForUpdateQueryExtensions.Marker)
                return true;
            if (!trimmed.StartsWith("--", StringComparison.Ordinal) && trimmed.Length > 0)
                return false;
        }
        return false;
    }
}
