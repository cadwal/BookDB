using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using BookDB.Data.DbContexts;
using BookDB.Data.Interfaces;
using BookDB.Models.Results;
using BookDB.Models.Entities;
using BookDB.Models.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using MySqlConnector;
using Xunit;

namespace BookDB.Data.MySql.Tests;

/// <summary>
/// Verifies the MySQL/MariaDB maintenance provider against a live container: the sanity/connectivity check
/// (version + per-table counts, no PRAGMA), the OPTIMIZE + ANALYZE TABLE optimize pass, and that
/// information_schema yields a non-zero size — each via the real AddMySqlProvider registration. Run on both
/// engines via the subclasses at the bottom.
/// </summary>
public abstract class MySqlMaintenanceProviderTests
{
    private readonly MySqlTestDbFixture _fixture;

    protected MySqlMaintenanceProviderTests(MySqlTestDbFixture fixture) => _fixture = fixture;

    // Synchronous IProgress so reported steps are observable immediately (Progress<T> marshals asynchronously).
    private sealed class StepCollector : IProgress<MaintenanceStep>
    {
        public List<MaintenanceStep> Steps { get; } = new();
        public void Report(MaintenanceStep value) => Steps.Add(value);
    }

    private async Task<(ServiceProvider sp, IDbContextFactory<BookDbContext> factory, IMaintenanceProvider provider)>
        BuildAsync(CancellationToken ct)
    {
        var runner = new MySqlDbUpRunner(_fixture.ConnectionString, NullLogger<DatabaseStartupService>.Instance);
        await runner.RunAsync(new Progress<(int applied, int total)>(), ct);

        var services = new ServiceCollection();
        services.AddSingleton<IDataChangeTracker, DataChangeTracker>();
        services.AddMySqlProvider(_fixture.ConnectionString);
        var sp = services.BuildServiceProvider();
        return (sp, sp.GetRequiredService<IDbContextFactory<BookDbContext>>(), sp.GetRequiredService<IMaintenanceProvider>());
    }

    [Fact]
    public async Task CheckIntegrity_ReturnsOk_WithVersionAndCounts()
    {
        Assert.SkipUnless(_fixture.IsAvailable, _fixture.SkipReason);
        var ct = TestContext.Current.CancellationToken;
        var (sp, _, provider) = await BuildAsync(ct);
        await using var scope = sp;

        var steps = new StepCollector();
        var result = await provider.CheckIntegrityAsync(steps, ct);

        Assert.Equal(MaintenanceCheckStatus.Ok, result.Status);
        Assert.Empty(result.ForeignKeyViolations);
        Assert.Contains(result.IntegrityMessages, m => m.StartsWith("Server version:", StringComparison.Ordinal));
        // CHECK TABLE reports a sound table as "OK" — Book is a base table and must be present and healthy.
        Assert.Contains(result.IntegrityMessages, m => m.Equals("Book: OK", StringComparison.Ordinal));
        Assert.Contains(MaintenanceStep.CheckingIntegrity, steps.Steps);
        // The covered base tables are reported so the UI can list how many were checked.
        Assert.Contains("Book", result.TablesChecked);
    }

    [Fact]
    public async Task OptimizeAndRepair_Succeeds_ReportsStep_AndNonZeroSize()
    {
        Assert.SkipUnless(_fixture.IsAvailable, _fixture.SkipReason);
        var ct = TestContext.Current.CancellationToken;
        var (sp, factory, provider) = await BuildAsync(ct);
        await using var scope = sp;

        // Seed a row so the schema has data — keeps the optimize pass realistic on a fresh container.
        await using (var db = await factory.CreateDbContextAsync(ct))
        {
            db.Books.Add(new Book { Title = $"Maintenance {Guid.NewGuid():N}" });
            await db.SaveChangesAsync(ct);
        }

        var steps = new StepCollector();
        var result = await provider.OptimizeAndRepairAsync(steps, ct);

        Assert.True(result.Success, result.ErrorMessage);
        Assert.Null(result.ErrorMessage);
        Assert.True(result.SizeBeforeBytes > 0, "information_schema size should be non-zero before optimize.");
        Assert.True(result.SizeAfterBytes > 0, "information_schema size should be non-zero after optimize.");
        Assert.Contains(MaintenanceStep.Vacuum, steps.Steps);
        // The optimized base tables are reported so the UI can list how many were optimized.
        Assert.Contains("Book", result.TablesOptimized);
    }

    [Fact]
    public async Task OptimizeAndRepair_StatementCutOffByItsTimeout_IsReportedInterrupted_NotCorrupt()
    {
        Assert.SkipUnless(_fixture.IsAvailable, _fixture.SkipReason);
        var ct = TestContext.Current.CancellationToken;
        var (sp, _, _) = await BuildAsync(ct);
        await using var scope = sp;
        var shortTimeoutProvider = new MySqlMaintenanceProvider(
            sp.GetRequiredService<IDbContextFactory<BookDbContext>>(),
            sp.GetRequiredService<IConnectionFailureClassifier>(),
            TimeSpan.FromSeconds(1));

        // A write lock on Book holds any OPTIMIZE of it at the metadata lock, so the statement outlasts its
        // one-second timeout however fast the server is.
        await using var locker = new MySqlConnection(_fixture.ConnectionString);
        await locker.OpenAsync(ct);
        await using (var lockCommand = locker.CreateCommand())
        {
            lockCommand.CommandText = "LOCK TABLES `Book` WRITE";
            await lockCommand.ExecuteNonQueryAsync(ct);
        }

        var interrupted = await shortTimeoutProvider.OptimizeAndRepairAsync(new StepCollector(), ct);

        await using (var unlockCommand = locker.CreateCommand())
        {
            unlockCommand.CommandText = "UNLOCK TABLES";
            await unlockCommand.ExecuteNonQueryAsync(ct);
        }

        Assert.False(interrupted.Success);
        Assert.Null(interrupted.ErrorMessage);
        Assert.NotNull(interrupted.Interruption);
        Assert.Equal("Book", interrupted.Interruption.Table);
        Assert.DoesNotContain("Book", interrupted.Interruption.TablesNotReached);

        // Nothing was damaged: with the lock gone, the registered provider optimizes every table.
        var afterwards = await sp.GetRequiredService<IMaintenanceProvider>().OptimizeAndRepairAsync(new StepCollector(), ct);
        Assert.True(afterwards.Success, afterwards.ErrorMessage);
        Assert.Null(afterwards.Interruption);
        // The tables named as not reached are exactly those after Book in the pass's own order.
        var order = afterwards.TablesOptimized.ToList();
        Assert.Equal(order.Skip(order.IndexOf("Book") + 1), interrupted.Interruption.TablesNotReached);
    }

    [Fact]
    public async Task OptimizeAndRepair_CutOffAfterAnEarlierTableFailed_StillReportsThatTablesError()
    {
        Assert.SkipUnless(_fixture.IsAvailable, _fixture.SkipReason);
        var ct = TestContext.Current.CancellationToken;
        // A database of its own, since the damaged table would fail every other test's pass.
        var name = "maintenance_" + Guid.NewGuid().ToString("N");
        var connectionString = new MySqlConnectionStringBuilder(_fixture.ConnectionString)
        {
            UserID = "root", Database = name, Pooling = false,
        }.ConnectionString;
        await using var root = new MySqlConnection(
            new MySqlConnectionStringBuilder(connectionString) { Database = string.Empty }.ConnectionString);
        await root.OpenAsync(ct);
        async Task ExecuteAsync(string sql)
        {
            await using var command = new MySqlCommand(sql, root);
            await command.ExecuteNonQueryAsync(ct);
        }

        await ExecuteAsync($"CREATE DATABASE `{name}`");
        try
        {
            await ExecuteAsync($"USE `{name}`");
            await ExecuteAsync("CREATE TABLE `Book` (`Id` INT PRIMARY KEY) ENGINE=InnoDB");
            // A table whose data file is gone answers OPTIMIZE with an error row, as a damaged one does.
            await ExecuteAsync("CREATE TABLE `Archive` (`Id` INT PRIMARY KEY) ENGINE=InnoDB");
            await ExecuteAsync("ALTER TABLE `Archive` DISCARD TABLESPACE");
            var services = new ServiceCollection();
            services.AddSingleton<IDataChangeTracker, DataChangeTracker>();
            services.AddMySqlProvider(connectionString);
            await using var sp = services.BuildServiceProvider();
            var provider = new MySqlMaintenanceProvider(
                sp.GetRequiredService<IDbContextFactory<BookDbContext>>(),
                sp.GetRequiredService<IConnectionFailureClassifier>(),
                TimeSpan.FromSeconds(1));
            await ExecuteAsync("LOCK TABLES `Book` WRITE");

            var result = await provider.OptimizeAndRepairAsync(new StepCollector(), ct);

            await ExecuteAsync("UNLOCK TABLES");
            Assert.False(result.Success);
            Assert.Equal("Book", result.Interruption?.Table);
            Assert.StartsWith("Archive: ", result.ErrorMessage);
        }
        finally
        {
            await ExecuteAsync("UNLOCK TABLES");
            await ExecuteAsync($"DROP DATABASE `{name}`");
        }
    }

    [Fact]
    public async Task CheckIntegrity_StatementCutOffByItsTimeout_IsReportedInterrupted_NotCorrupt()
    {
        Assert.SkipUnless(_fixture.IsAvailable, _fixture.SkipReason);
        var ct = TestContext.Current.CancellationToken;
        var (sp, _, _) = await BuildAsync(ct);
        await using var scope = sp;
        var shortTimeoutProvider = new MySqlMaintenanceProvider(
            sp.GetRequiredService<IDbContextFactory<BookDbContext>>(),
            sp.GetRequiredService<IConnectionFailureClassifier>(),
            TimeSpan.FromSeconds(1));

        // A write lock on Book holds a CHECK of it at the metadata lock, past its one-second timeout.
        await using var locker = new MySqlConnection(_fixture.ConnectionString);
        await locker.OpenAsync(ct);
        await using (var lockCommand = locker.CreateCommand())
        {
            lockCommand.CommandText = "LOCK TABLES `Book` WRITE";
            await lockCommand.ExecuteNonQueryAsync(ct);
        }

        var interrupted = await shortTimeoutProvider.CheckIntegrityAsync(new StepCollector(), ct);

        await using (var unlockCommand = locker.CreateCommand())
        {
            unlockCommand.CommandText = "UNLOCK TABLES";
            await unlockCommand.ExecuteNonQueryAsync(ct);
        }

        Assert.Equal(MaintenanceCheckStatus.Interrupted, interrupted.Status);
        Assert.NotNull(interrupted.Interruption);
        Assert.Equal("Book", interrupted.Interruption.Table);
        Assert.DoesNotContain("Book", interrupted.TablesChecked);
        Assert.DoesNotContain(interrupted.IntegrityMessages, m => m.Contains("Corrupt", StringComparison.OrdinalIgnoreCase));

        var afterwards = await sp.GetRequiredService<IMaintenanceProvider>().CheckIntegrityAsync(new StepCollector(), ct);
        Assert.Equal(MaintenanceCheckStatus.Ok, afterwards.Status);
        Assert.Null(afterwards.Interruption);
        var order = afterwards.TablesChecked.ToList();
        var bookAt = order.IndexOf("Book");
        Assert.Equal(order.Take(bookAt), interrupted.TablesChecked);
        Assert.Equal(order.Skip(bookAt + 1), interrupted.Interruption.TablesNotReached);
    }
}

public sealed class MySqlServerMaintenanceProviderTests : MySqlMaintenanceProviderTests, IClassFixture<MySqlServerFixture>
{
    public MySqlServerMaintenanceProviderTests(MySqlServerFixture fixture) : base(fixture) { }
}

public sealed class MariaDbMaintenanceProviderTests : MySqlMaintenanceProviderTests, IClassFixture<MariaDbFixture>
{
    public MariaDbMaintenanceProviderTests(MariaDbFixture fixture) : base(fixture) { }
}
