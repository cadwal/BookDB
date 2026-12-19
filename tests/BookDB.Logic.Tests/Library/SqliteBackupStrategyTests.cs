using System;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Threading.Tasks;
using BookDB.Data.DbContexts;
using BookDB.Data.Sqlite;
using BookDB.Models.Configuration;
using BookDB.Models.Entities;
using DbUp;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;
using BookDB.TestSupport;

namespace BookDB.Logic.Tests.Library;

public sealed class SqliteBackupStrategyTests : IDisposable
{
    private readonly string _dbPath;
    private readonly TestBookDbContextFactory _factory;
    private readonly AppSettings _appSettings;
    private readonly string _tempWorkDir;

    public SqliteBackupStrategyTests()
    {
        _dbPath = Path.Combine(TestTemp.Root, $"bookdb_strategy_test_{Guid.NewGuid():N}.db");
        var connectionString = $"Data Source={_dbPath}";

        var upgrader = SqliteExtensions.SqliteDatabase(DeployChanges.To, connectionString)
            .WithScriptsEmbeddedInAssembly(
                Assembly.GetAssembly(typeof(SqliteDbUpRunner))!,
                name => name.Contains(".Migrations."))
            .LogToNowhere()
            .Build();
        var result = upgrader.PerformUpgrade();
        if (!result.Successful)
            throw new InvalidOperationException($"DbUp migration failed: {result.Error}");

        var options = new DbContextOptionsBuilder<BookDbContext>()
            .UseBookDbSqlite(connectionString)
            .UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking)
            .Options;
        _factory = new TestBookDbContextFactory(options);
        _appSettings = new AppSettings { SqliteLibraryPath = _dbPath };

        _tempWorkDir = Path.Combine(TestTemp.Root, $"bookdb_strategy_workdir_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempWorkDir);
    }

    public void Dispose()
    {
        SqliteTestDatabase.Delete(_dbPath);
        try { Directory.Delete(_tempWorkDir, recursive: true); } catch { /* best effort */ }
    }

    [Fact]
    public void SupportsFileBackup_IsTrue()
        => Assert.True(new SqliteBackupStrategy(_factory, _appSettings).SupportsFileBackup);

    [Fact]
    public async Task BackupAsync_WritesZipContainingLibraryDb()
    {
        var ct = TestContext.Current.CancellationToken;
        var strategy = new SqliteBackupStrategy(_factory, _appSettings);

        var zipPath = await strategy.BackupAsync(_tempWorkDir, ct, explicitFileName: "backup.zip");

        Assert.True(File.Exists(zipPath));
        using var archive = ZipFile.OpenRead(zipPath);
        Assert.Contains(archive.Entries, e => e.FullName == "library.db");
    }

    [Fact]
    public async Task BackupAsync_OverAnExistingBackup_ReplacesIt()
    {
        var ct = TestContext.Current.CancellationToken;
        var strategy = new SqliteBackupStrategy(_factory, _appSettings);
        await File.WriteAllTextAsync(Path.Combine(_tempWorkDir, "backup.zip"), "an earlier backup", ct);

        var zipPath = await strategy.BackupAsync(_tempWorkDir, ct, explicitFileName: "backup.zip");

        using var archive = ZipFile.OpenRead(zipPath);
        Assert.Contains(archive.Entries, e => e.FullName == "library.db");
    }

    [Fact]
    public async Task BackupAsync_ThatFailsPartway_LeavesNothingThatLooksLikeABackup()
    {
        var ct = TestContext.Current.CancellationToken;
        // Held open by this test, the config file cannot be added once the library is in the archive
        var configPath = Path.Combine(_tempWorkDir, "config.json");
        await using var held = new FileStream(configPath, FileMode.Create, FileAccess.ReadWrite, FileShare.None);
        _appSettings.ConfigPath = configPath;
        var destination = Directory.CreateDirectory(Path.Combine(_tempWorkDir, "backups")).FullName;

        await Assert.ThrowsAnyAsync<IOException>(
            () => new SqliteBackupStrategy(_factory, _appSettings).BackupAsync(destination, ct, explicitFileName: "backup.zip"));

        Assert.Empty(Directory.GetFiles(destination));
    }

    [Fact]
    public async Task BackupAsync_SnapshotContainsCommittedData()
    {
        var ct = TestContext.Current.CancellationToken;

        // Commit a row through one context, then back up while the EF connection pool is still open —
        // the scenario the old checkpoint-then-copy could miss. VACUUM INTO must capture it.
        await using (var seed = await _factory.CreateDbContextAsync(ct))
        {
            seed.Publishers.Add(new Publisher { Name = "Backup Snapshot Publisher" });
            await seed.SaveChangesAsync(ct);
        }

        var strategy = new SqliteBackupStrategy(_factory, _appSettings);
        var zipPath = await strategy.BackupAsync(_tempWorkDir, ct, explicitFileName: "data.zip");

        var extractDir = Path.Combine(_tempWorkDir, "extract");
        ZipFile.ExtractToDirectory(zipPath, extractDir);

        // Unpooled: a pooled handle would outlive the test and keep the extracted copy open.
        await using var connection = new SqliteConnection(
            $"Data Source={Path.Combine(extractDir, "library.db")};Pooling=False");
        await connection.OpenAsync(ct);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT count(*) FROM Publisher WHERE Name = 'Backup Snapshot Publisher'";
        var count = Convert.ToInt64(await command.ExecuteScalarAsync(ct));

        Assert.Equal(1, count);
    }
}
