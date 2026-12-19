using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using BookDB.Data.DbContexts;
using BookDB.Data.Interfaces;
using BookDB.Models.Results;
using Microsoft.EntityFrameworkCore;
using MySqlConnector;
using Serilog;

namespace BookDB.Data.MySql;

/// <summary>
/// MySQL/MariaDB maintenance. The read-only "check" runs <c>CHECK TABLE</c> over every base table — the real
/// analog to SQLite's <c>PRAGMA integrity_check</c> (Postgres has none) — plus a server-version report; a table
/// reporting an <c>error</c> row maps to <see cref="MaintenanceCheckStatus.IntegrityFailed"/>. The
/// "optimize/repair" is <c>OPTIMIZE TABLE</c> (InnoDB rebuilds the table to reclaim space) followed by
/// <c>ANALYZE TABLE</c> to refresh the optimizer statistics — the SQLite REINDEX/VACUUM and Postgres
/// VACUUM (ANALYZE) analog. No PRAGMA or VACUUM is ever emitted. Size before/after come from
/// <c>information_schema.tables</c>. The provider-neutral safety backup is taken by
/// <c>DatabaseMaintenanceService</c>, not here.
/// </summary>
public sealed class MySqlMaintenanceProvider : IMaintenanceProvider
{
    /// <summary>
    /// The time one <c>CHECK</c>, <c>OPTIMIZE</c> or <c>ANALYZE</c> of one table may run before the client cuts it
    /// off. Judged, not measured: the bound is there to end a hung server, not to pace the work, and a table of a real
    /// library takes seconds. The experiment that would settle it is timing the pass on the largest library a user
    /// reports.
    /// </summary>
    public static readonly TimeSpan DefaultStatementTimeout = TimeSpan.FromMinutes(10);

    // The client's timer and the statement's first error row do not land on the same instant.
    private static readonly TimeSpan CutOffTolerance = TimeSpan.FromMilliseconds(500);

    private readonly IDbContextFactory<BookDbContext> _factory;
    private readonly IConnectionFailureClassifier _connectionFailureClassifier;
    private readonly TimeSpan _statementTimeout;

    public MySqlMaintenanceProvider(
        IDbContextFactory<BookDbContext> factory,
        IConnectionFailureClassifier connectionFailureClassifier,
        TimeSpan? statementTimeout = null)
    {
        _factory = factory;
        _connectionFailureClassifier = connectionFailureClassifier;
        _statementTimeout = statementTimeout ?? DefaultStatementTimeout;
    }

    public async Task<MaintenanceCheckResult> CheckIntegrityAsync(
        IProgress<MaintenanceStep>? progress, CancellationToken ct)
    {
        var messages = new List<string>();
        try
        {
            await using var dbContext = await _factory.CreateDbContextAsync(ct);
            await dbContext.Database.OpenConnectionAsync(ct);
            var connection = dbContext.Database.GetDbConnection();

            progress?.Report(MaintenanceStep.CheckingIntegrity);

            // VERSION() returns just the version string (e.g. "8.0.40" or "11.4.2-MariaDB"); label it so the log
            // line is self-describing.
            messages.Add($"Server version: {await ScalarStringAsync(connection, "SELECT VERSION()", ct)}");

            var tables = await ReadBaseTableNamesAsync(connection, ct);
            var integrityFailed = false;
            // A sound table reports Msg_type='status' / Msg_text='OK'; real corruption reports an 'error' row. One
            // statement per table, for the reason the optimize pass gives.
            for (var index = 0; index < tables.Count; index++)
            {
                var outcome = await RunTableStatementAsync(connection, "CHECK", tables[index], ct);
                if (outcome.CutOff)
                {
                    var interruption = Interruption(tables, index, "CHECK");
                    var checkedTables = tables.Take(index).ToList();
                    return new MaintenanceCheckResult(
                        integrityFailed ? MaintenanceCheckStatus.IntegrityFailed : MaintenanceCheckStatus.Interrupted,
                        messages,
                        Array.Empty<string>()) { TablesChecked = checkedTables, Interruption = interruption };
                }

                foreach (var row in outcome.Rows)
                {
                    messages.Add($"{row.Table}: {row.MessageText}");
                    if (row.IsError)
                        integrityFailed = true;
                }
            }

            var status = integrityFailed ? MaintenanceCheckStatus.IntegrityFailed : MaintenanceCheckStatus.Ok;
            Log.Information(
                "MySqlMaintenanceProvider: CHECK TABLE status {Status} ({TableCount} tables checked)",
                status, tables.Count);

            // No cross-table FK scan — InnoDB enforces FKs continuously, so dangling references can't exist; the
            // FK-violation list (the SQLite PRAGMA foreign_key_check analog) stays empty.
            return new MaintenanceCheckResult(status, messages, Array.Empty<string>()) { TablesChecked = tables };
        }
        catch (Exception ex)
        {
            Log.Error(ex, "MySqlMaintenanceProvider: CheckIntegrityAsync failed");
            // CHECK TABLE can abort the server on already-corrupt InnoDB data, dropping the connection mid-check.
            // A connection loss is not an integrity verdict — say so, so the detail doesn't imply on-disk
            // corruption. (Status stays IntegrityFailed: MaintenanceCheckStatus has no connection-loss member,
            // and a failed check is still a failure the caller must surface.)
            messages.Add(_connectionFailureClassifier.IsConnectionLoss(ex)
                ? $"The database connection was lost during the check; the result is inconclusive ({ex.Message})."
                : ex.Message);
            return new MaintenanceCheckResult(MaintenanceCheckStatus.IntegrityFailed, messages, Array.Empty<string>());
        }
    }

    public async Task<MaintenanceRepairResult> OptimizeAndRepairAsync(
        IProgress<MaintenanceStep>? progress, CancellationToken ct)
    {
        long sizeBefore = 0, sizeAfter = 0;
        try
        {
            await using var dbContext = await _factory.CreateDbContextAsync(ct);
            await dbContext.Database.OpenConnectionAsync(ct);
            var connection = dbContext.Database.GetDbConnection();

            sizeBefore = await DatabaseSizeBytesAsync(connection, ct);

            // Optimize the live base tables (same source as the integrity check), not a hardcoded list that could
            // drift from the schema or name a table a partial migration hasn't created yet.
            var tables = await ReadBaseTableNamesAsync(connection, ct);
            if (tables.Count == 0)
                return new MaintenanceRepairResult(true, null, sizeBefore, sizeBefore, null);

            // OPTIMIZE TABLE on InnoDB recreates the table to reclaim free space (it permits concurrent DML via
            // online DDL); ANALYZE TABLE then refreshes the optimizer statistics. One statement per table, so a
            // statement the client cuts off at its timeout is known by table and the tables after it are known to
            // be untouched: the server answers a cut-off statement with an error row for the table it was on and a
            // "Corrupt" row for every table after, which says nothing about the data.
            progress?.Report(MaintenanceStep.Vacuum);
            var errors = new List<string>();
            for (var index = 0; index < tables.Count; index++)
            {
                foreach (var statement in new[] { "OPTIMIZE", "ANALYZE" })
                {
                    var outcome = await RunTableStatementAsync(connection, statement, tables[index], ct);
                    if (outcome.CutOff)
                    {
                        // The size is not read again: the cut may have broken the connection, and a failed read
                        // would hide where the pass stopped.
                        return new MaintenanceRepairResult(false, null, sizeBefore, sizeBefore, ErrorDetail(errors))
                        {
                            Interruption = Interruption(tables, index, statement),
                        };
                    }

                    errors.AddRange(outcome.Rows.Where(row => row.IsError).Select(row => $"{row.Table}: {row.MessageText}"));
                }
            }

            sizeAfter = await DatabaseSizeBytesAsync(connection, ct);

            if (ErrorDetail(errors) is { } detail)
                return new MaintenanceRepairResult(false, null, sizeBefore, sizeAfter, detail);

            Log.Information(
                "MySqlMaintenanceProvider: OPTIMIZE + ANALYZE complete — {Before} -> {After} bytes ({Tables} tables)",
                sizeBefore, sizeAfter, tables.Count);
            return new MaintenanceRepairResult(true, null, sizeBefore, sizeAfter, null) { TablesOptimized = tables };
        }
        catch (Exception ex)
        {
            Log.Error(ex, "MySqlMaintenanceProvider: OptimizeAndRepairAsync failed");
            return new MaintenanceRepairResult(false, null, sizeBefore, sizeAfter, ex.Message);
        }
    }

    private static string? ErrorDetail(List<string> errors)
    {
        if (errors.Count == 0)
            return null;
        var detail = string.Join("; ", errors);
        Log.Warning("MySqlMaintenanceProvider: OPTIMIZE/ANALYZE reported errors — {Errors}", detail);
        return detail;
    }

    private MaintenanceInterruption Interruption(List<string> tables, int index, string statement)
    {
        var notReached = tables.Skip(index + 1).ToList();
        Log.Warning(
            "MySqlMaintenanceProvider: {Statement} TABLE {Table} ran longer than {Timeout} and was cut off; " +
            "not reached: {NotReached}",
            statement, tables[index], _statementTimeout, notReached.Count > 0 ? string.Join(", ", notReached) : "none");
        return new MaintenanceInterruption(tables[index], notReached);
    }

    private sealed record TableMessage(string Table, bool IsError, string MessageText);

    private sealed record TableStatementOutcome(bool CutOff, IReadOnlyList<TableMessage> Rows);

    // CHECK, OPTIMIZE and ANALYZE TABLE each return one or more rows per table (Table, Op, Msg_type, Msg_text). InnoDB
    // emits a benign Msg_type='note' ("Table does not support optimize, doing recreate + analyze instead"); only an
    // 'error' row is a real failure. A statement the client cuts off either throws or, depending on where the server
    // was, returns error rows at the timeout; both are a cut, not a verdict on the table.
    private async Task<TableStatementOutcome> RunTableStatementAsync(
        DbConnection connection, string statement, string table, CancellationToken cancellationToken)
    {
        var timeoutSeconds = Math.Max(1, (int)Math.Ceiling(_statementTimeout.TotalSeconds));
        var started = Stopwatch.GetTimestamp();
        var rows = new List<TableMessage>();
        try
        {
            await using var command = connection.CreateCommand();
            command.CommandText = $"{statement} TABLE `{table}`";
            command.CommandTimeout = timeoutSeconds;
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                rows.Add(new TableMessage(
                    Unqualify(reader.GetString(0)),
                    string.Equals(reader.GetString(2), "error", StringComparison.OrdinalIgnoreCase),
                    reader.GetString(3)));
            }
        }
        catch (MySqlException ex) when (
            ex.ErrorCode is MySqlErrorCode.CommandTimeoutExpired or MySqlErrorCode.QueryInterrupted)
        {
            return new TableStatementOutcome(true, rows);
        }

        var cutOff = rows.Any(row => row.IsError)
            && Stopwatch.GetElapsedTime(started) >= TimeSpan.FromSeconds(timeoutSeconds) - CutOffTolerance;
        return new TableStatementOutcome(cutOff, rows);
    }

    // Bytes used by the current schema, summed across all its tables (information_schema lags slightly behind
    // live writes but is the only portable size source; it is exact enough for a before/after delta).
    private static Task<long> DatabaseSizeBytesAsync(DbConnection connection, CancellationToken ct) =>
        ScalarLongAsync(
            connection,
            "SELECT COALESCE(SUM(`data_length` + `index_length`), 0) FROM `information_schema`.`tables` " +
            "WHERE `table_schema` = DATABASE()",
            ct);

    // Base tables in the current schema (excludes views), so CHECK TABLE never hits a non-checkable object. In name
    // order, so the tables an interrupted pass did not reach are the same set on every run.
    private static async Task<List<string>> ReadBaseTableNamesAsync(DbConnection connection, CancellationToken ct)
    {
        await using var cmd = connection.CreateCommand();
        cmd.CommandText =
            "SELECT `table_name` FROM `information_schema`.`tables` " +
            "WHERE `table_schema` = DATABASE() AND `table_type` = 'BASE TABLE' ORDER BY `table_name`";
        var names = new List<string>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
            names.Add(reader.GetString(0));
        return names;
    }

    // The statements report the table schema-qualified (e.g. "bookdb.Book"); keep just the table name for display.
    private static string Unqualify(string qualifiedTable)
    {
        var dot = qualifiedTable.LastIndexOf('.');
        return dot >= 0 ? qualifiedTable[(dot + 1)..] : qualifiedTable;
    }

    private static async Task<long> ScalarLongAsync(DbConnection connection, string sql, CancellationToken ct)
    {
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = sql;
        return Convert.ToInt64(await cmd.ExecuteScalarAsync(ct));
    }

    private static async Task<string> ScalarStringAsync(DbConnection connection, string sql, CancellationToken ct)
    {
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = sql;
        return (await cmd.ExecuteScalarAsync(ct))?.ToString() ?? string.Empty;
    }

}
