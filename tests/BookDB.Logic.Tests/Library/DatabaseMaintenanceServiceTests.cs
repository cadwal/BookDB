using BookDB.Data.Sqlite;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using BookDB.Data.DbContexts;
using BookDB.Data.Interfaces;
using BookDB.Logic.Library;
using BookDB.Models.Configuration;
using BookDB.Models.Entities;
using BookDB.Models.Progress;
using BookDB.Models.Results;
using DbUp;
using Microsoft.EntityFrameworkCore;
using Xunit;
using BookDB.TestSupport;

namespace BookDB.Logic.Tests.Library;

public sealed class DatabaseMaintenanceServiceTests : IDisposable
{
    private readonly string _dbPath;
    private readonly string _dataFolder = Directory.CreateDirectory(TestTemp.NewPath("")).FullName;
    private readonly TestBookDbContextFactory _factory;
    private readonly StubBackupService _backup = new();
    private readonly DatabaseMaintenanceService _sut;

    public DatabaseMaintenanceServiceTests()
    {
        _dbPath = Path.Combine(TestTemp.Root, $"bookdb_maint_test_{Guid.NewGuid():N}.db");
        var connectionString = $"Data Source={_dbPath}";

        var upgrader = SqliteExtensions.SqliteDatabase(DeployChanges.To, connectionString)
            .WithScriptsEmbeddedInAssembly(
                Assembly.GetAssembly(typeof(BookDB.Data.Sqlite.SqliteDbUpRunner))!,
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
        var appSettings = new AppSettings { SqliteLibraryPath = _dbPath, ConfigPath = ConfigPath };
        _sut = new DatabaseMaintenanceService(
            new BookDB.Data.Sqlite.SqliteMaintenanceProvider(_factory, appSettings), _backup, appSettings,
            new TextNormalizationPass(_factory), new LibraryCurrencies(_factory));
    }

    public void Dispose()
    {
        SqliteTestDatabase.Delete(_dbPath);
    }

    private string ConfigPath => Path.Combine(_dataFolder, "config.json");

    private string SafetyFolder => Path.Combine(_dataFolder, DatabaseMaintenanceService.SafetyBackupFolderName);

    [Fact]
    public async Task CheckIntegrityAsync_HealthyDatabase_ReturnsOk()
    {
        var ct = TestContext.Current.CancellationToken;
        var progress = new RecordingProgress<MaintenanceStep>();

        var result = await _sut.CheckIntegrityAsync(ct, progress);

        Assert.Equal(MaintenanceCheckStatus.Ok, result.Status);
        Assert.Empty(result.ForeignKeyViolations);
        Assert.Equal(new[] { "ok" }, result.IntegrityMessages);
        Assert.Equal(
            new[] { MaintenanceStep.CheckingIntegrity, MaintenanceStep.CheckingForeignKeys },
            progress.Reports);
        // The user tables are reported; SQLite internals and the FTS5 indexes + their shadow tables are excluded.
        Assert.Contains("Book", result.TablesChecked);
        Assert.DoesNotContain(result.TablesChecked, t => t.StartsWith("fts_", StringComparison.Ordinal));
        Assert.DoesNotContain(result.TablesChecked, t => t.StartsWith("sqlite_", StringComparison.Ordinal));
    }

    [Fact]
    public async Task OptimizeAndRepairAsync_HealthyDatabase_SucceedsAndWritesSafetyBackup()
    {
        var ct = TestContext.Current.CancellationToken;
        var progress = new RecordingProgress<MaintenanceStep>();

        var result = await _sut.OptimizeAndRepairAsync(ct, progress);

        Assert.True(result.Success);
        Assert.False(string.IsNullOrEmpty(result.SafetyBackupPath));
        Assert.True(File.Exists(result.SafetyBackupPath));
        Assert.Equal(
            new[]
            {
                MaintenanceStep.SafetyBackup,
                MaintenanceStep.Reindex,
                MaintenanceStep.Vacuum,
                MaintenanceStep.Checkpoint,
            },
            progress.Reports);
        Assert.Contains("Book", result.TablesOptimized);
        Assert.DoesNotContain(result.TablesOptimized, t => t.StartsWith("fts_", StringComparison.Ordinal));
    }

    [Fact]
    public async Task OptimizeAndRepairAsync_LeavesDatabaseUsable()
    {
        var ct = TestContext.Current.CancellationToken;

        await _sut.OptimizeAndRepairAsync(ct);

        // The database is still healthy and queryable after a repair pass.
        var after = await _sut.CheckIntegrityAsync(ct);
        Assert.Equal(MaintenanceCheckStatus.Ok, after.Status);

        await using var dbContext = _factory.CreateDbContext();
        var bookCount = await dbContext.Books.CountAsync(ct);
        Assert.Equal(0, bookCount);
    }

    [Fact]
    public async Task OptimizeAndRepairAsync_RemoteBackend_TakesCsvSafetyBackup()
    {
        // A backend without a file-format backup (e.g. PostgreSQL) must fall back to the CSV archive for the
        // pre-repair safety backup instead of throwing.
        var backup = new StubBackupService { SupportsFile = false };
        var sut = new DatabaseMaintenanceService(
            new StubMaintenanceProvider(), backup, new AppSettings { ConfigPath = ConfigPath },
            new TextNormalizationPass(_factory), new LibraryCurrencies(_factory));

        var result = await sut.OptimizeAndRepairAsync(TestContext.Current.CancellationToken);

        Assert.True(result.Success);
        Assert.True(backup.CsvUsed);
        Assert.False(backup.SqliteUsed);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheBackupBeforeAWrite_IsTakenAsASafetyBackup_NotAsTheUsers(bool supportsFile)
    {
        var backup = new StubBackupService { SupportsFile = supportsFile };
        var sut = new DatabaseMaintenanceService(
            new StubMaintenanceProvider(), backup, new AppSettings { ConfigPath = ConfigPath },
            new TextNormalizationPass(_factory), new LibraryCurrencies(_factory));

        await sut.OptimizeAndRepairAsync(TestContext.Current.CancellationToken);

        Assert.True(backup.TakenAsSafetyBackup);
    }

    [Fact]
    public async Task OptimizeAndRepairAsync_KeepsTheSafetyBackupBesideTheConfig_NotInTemp()
    {
        // The one copy that exists so a repair cannot lose data must not sit where any cleaner may empty it.
        var result = await _sut.OptimizeAndRepairAsync(TestContext.Current.CancellationToken);

        Assert.True(result.Success);
        Assert.Equal(SafetyFolder, Path.GetDirectoryName(result.SafetyBackupPath));
    }

    [Fact]
    public async Task OptimizeAndRepairAsync_KeepsOnlyTheNewestSafetyBackups_AndNothingElseInTheFolder()
    {
        Directory.CreateDirectory(SafetyFolder);
        var oldest = DateTime.UtcNow.AddDays(-30);
        var older = Enumerable.Range(0, DatabaseMaintenanceService.SafetyBackupsKept + 2)
            .Select(i =>
            {
                var path = Path.Combine(SafetyFolder, $"bookdb-maintenance-safety-2026-01-{i + 1:00}-120000.zip");
                File.WriteAllText(path, "older safety backup");
                File.SetLastWriteTimeUtc(path, oldest.AddDays(i));
                return path;
            })
            .ToList();
        var unrelated = Path.Combine(SafetyFolder, "notes.zip");
        File.WriteAllText(unrelated, "not a safety backup");
        File.SetLastWriteTimeUtc(unrelated, oldest.AddDays(-1));

        var result = await _sut.OptimizeAndRepairAsync(TestContext.Current.CancellationToken);

        Assert.True(result.Success);
        var kept = Directory.GetFiles(SafetyFolder, "bookdb-maintenance-safety-*.zip")
            .Order(StringComparer.Ordinal)
            .ToArray();
        var expected = older.TakeLast(DatabaseMaintenanceService.SafetyBackupsKept - 1)
            .Append(result.SafetyBackupPath!)
            .Order(StringComparer.Ordinal)
            .ToArray();
        Assert.Equal(expected, kept);
        Assert.True(File.Exists(unrelated));
    }

    [Fact]
    public async Task OptimizeAndRepairAsync_RepairsEvenWhenTheOldSafetyBackupsCannotBeListed()
    {
        // Pruning is housekeeping after the new copy exists; a folder that cannot be read then must not
        // turn into a failed safety backup and stop the repair.
        var backup = new StubBackupService { RemoveFolderAfterWriting = true };
        var sut = new DatabaseMaintenanceService(
            new StubMaintenanceProvider(), backup, new AppSettings { ConfigPath = ConfigPath },
            new TextNormalizationPass(_factory), new LibraryCurrencies(_factory));

        var result = await sut.OptimizeAndRepairAsync(TestContext.Current.CancellationToken);

        Assert.True(result.Success, result.ErrorMessage);
        Assert.Equal(backup.LastBackupPath, result.SafetyBackupPath);
    }

    [Fact]
    public async Task TwoActionsWithinOneSecond_EachKeepASafetyBackupOfTheirOwn()
    {
        var first = await _sut.OptimizeAndRepairAsync(TestContext.Current.CancellationToken);
        var second = await _sut.NormalizeTextAsync(TestContext.Current.CancellationToken);

        Assert.True(second.Success, second.ErrorMessage);
        Assert.NotEqual(first.SafetyBackupPath, second.SafetyBackupPath);
        Assert.True(File.Exists(first.SafetyBackupPath));
        Assert.True(File.Exists(second.SafetyBackupPath));
    }

    [Fact]
    public async Task NormalizeTextAsync_TakesTheSafetyBackupFirst_ThenComposesTheText()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        int bookId;
        await using (var db = await _factory.CreateDbContextAsync(cancellationToken))
        {
            var book = new Book { Title = "placeholder" };
            db.Books.Add(book);
            await db.SaveChangesAsync(cancellationToken);
            bookId = book.BookId;
            await db.Books.Where(b => b.BookId == bookId)
                .ExecuteUpdateAsync(u => u.SetProperty(b => b.Title, "Fra\u030An"), cancellationToken);
        }
        var progress = new RecordingProgress<MaintenanceStep>();

        var result = await _sut.NormalizeTextAsync(cancellationToken, progress);

        Assert.True(result.Success, result.ErrorMessage);
        Assert.True(File.Exists(result.SafetyBackupPath));
        Assert.Equal([MaintenanceStep.SafetyBackup, MaintenanceStep.NormalizingText], progress.Reports);
        Assert.Equal([new NormalizedColumn("Book", "Title", 1)], result.Columns);
        await using (var db = await _factory.CreateDbContextAsync(cancellationToken))
            Assert.Equal("Fr\u00E5n", (await db.Books.SingleAsync(b => b.BookId == bookId, cancellationToken)).Title);
    }

    [Fact]
    public async Task NormalizeTextAsync_WhenTheSafetyBackupFails_ChangesNothing()
    {
        var backup = new StubBackupService { SupportsFile = true };
        var sut = new DatabaseMaintenanceService(
            new StubMaintenanceProvider(), backup, new AppSettings(), new TextNormalizationPass(_factory), new LibraryCurrencies(_factory));

        var result = await sut.NormalizeTextAsync(TestContext.Current.CancellationToken);

        Assert.False(result.Success);
        Assert.Null(result.SafetyBackupPath);
        Assert.False(result.ChangedAnything);
    }

    [Fact]
    public async Task RelabelCurrencyAsync_TakesTheSafetyBackupFirst_ThenRelabels()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var bookId = await AddPricedBookAsync(12m, "$", cancellationToken);
        var reported = new RecordingProgress<string>();

        var result = await _sut.RelabelCurrencyAsync("$", "AUD", cancellationToken, reported);

        Assert.True(result.Success, result.ErrorMessage);
        Assert.Equal(1, result.Books);
        Assert.True(File.Exists(result.SafetyBackupPath));
        Assert.Equal([result.SafetyBackupPath!], reported.Reports);
        Assert.Equal((12m, "AUD"), await StoredPurchaseAsync(bookId, cancellationToken));
    }

    [Fact]
    public async Task ClearZeroPricesAsync_TakesTheSafetyBackupFirst_ThenClears()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var bookId = await AddPricedBookAsync(0m, "USD", cancellationToken);

        var result = await _sut.ClearZeroPricesAsync(cancellationToken);

        Assert.True(result.Success, result.ErrorMessage);
        Assert.Equal(1, result.Books);
        Assert.True(File.Exists(result.SafetyBackupPath));
        Assert.Equal(((decimal?)null, (string?)null), await StoredPurchaseAsync(bookId, cancellationToken));
    }

    [Fact]
    public async Task APriceChange_WhenTheSafetyBackupFails_ChangesNothing()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var bookId = await AddPricedBookAsync(0m, "$", cancellationToken);
        var sut = new DatabaseMaintenanceService(
            new StubMaintenanceProvider(), new StubBackupService { SupportsFile = true }, new AppSettings(),
            new TextNormalizationPass(_factory), new LibraryCurrencies(_factory));

        var relabel = await sut.RelabelCurrencyAsync("$", "AUD", cancellationToken);
        var clear = await sut.ClearZeroPricesAsync(cancellationToken);

        Assert.Equal((false, (string?)null, 0), (relabel.Success, relabel.SafetyBackupPath, relabel.Books));
        Assert.Equal((false, (string?)null, 0), (clear.Success, clear.SafetyBackupPath, clear.Books));
        Assert.Equal(((decimal?)0m, (string?)"$"), await StoredPurchaseAsync(bookId, cancellationToken));
    }

    private async Task<int> AddPricedBookAsync(decimal price, string currency, CancellationToken cancellationToken)
    {
        await using var db = await _factory.CreateDbContextAsync(cancellationToken);
        var book = new Book { Title = "Priced", PurchasePrice = price, PurchaseCurrency = currency };
        db.Books.Add(book);
        await db.SaveChangesAsync(cancellationToken);
        return book.BookId;
    }

    private async Task<(decimal?, string?)> StoredPurchaseAsync(int bookId, CancellationToken cancellationToken)
    {
        await using var db = await _factory.CreateDbContextAsync(cancellationToken);
        var book = await db.Books.SingleAsync(b => b.BookId == bookId, cancellationToken);
        return (book.PurchasePrice, book.PurchaseCurrency);
    }

    // Synchronous IProgress so reported steps are captured deterministically (no SynchronizationContext hops).
    private sealed class RecordingProgress<T> : IProgress<T>
    {
        public List<T> Reports { get; } = [];
        public void Report(T value) => Reports.Add(value);
    }

    // Records which safety-backup format was used and writes a real file so the test can assert it exists.
    private sealed class StubBackupService : IBackupService
    {
        public string? LastBackupPath { get; private set; }
        public bool SupportsFile { get; init; } = true;
        public bool SqliteUsed { get; private set; }
        public bool CsvUsed { get; private set; }
        public bool TakenAsSafetyBackup { get; private set; }
        public bool RemoveFolderAfterWriting { get; init; }

        public Task<string> BackupSqliteAsync(
            string destFolder, CancellationToken ct = default,
            string? explicitFileName = null, IProgress<ProgressUpdate<BackupProgressStep>>? progress = null,
            bool isSafetyBackup = false)
        {
            TakenAsSafetyBackup = isSafetyBackup;
            SqliteUsed = true;
            return Write(destFolder, explicitFileName ?? "backup.zip");
        }

        public Task<string> BackupCsvArchiveAsync(
            string destFolder, CancellationToken ct = default,
            string? explicitFileName = null, IProgress<ProgressUpdate<BackupProgressStep>>? progress = null,
            bool isSafetyBackup = false)
        {
            TakenAsSafetyBackup = isSafetyBackup;
            CsvUsed = true;
            return Write(destFolder, explicitFileName ?? "backup-csv.zip");
        }

        private Task<string> Write(string destFolder, string fileName)
        {
            Directory.CreateDirectory(destFolder);
            var path = Path.Combine(destFolder, fileName);
            File.WriteAllText(path, "stub safety backup");
            LastBackupPath = path;
            if (RemoveFolderAfterWriting)
                Directory.Delete(destFolder, recursive: true);
            return Task.FromResult(path);
        }

        public bool SupportsFileBackup => SupportsFile;

        public Task RestoreAsync(
            string backupZipPath, string safetyBackupFolder,
            CancellationToken ct = default, IProgress<ProgressUpdate<BackupProgressStep>>? progress = null)
            => throw new NotSupportedException();

        public Task AutoBackupIfEnabledAsync(CancellationToken ct = default, IProgress<ProgressUpdate<BackupProgressStep>>? progress = null)
            => Task.CompletedTask;

        public Task<bool> IsAutoBackupEnabledAsync(CancellationToken ct = default) => Task.FromResult(false);
        public Task<bool> ShouldAutoBackupAsync(CancellationToken ct = default) => Task.FromResult(false);
        public string GetCandidateSqlitePath(string destFolder) => string.Empty;
        public string GetCandidateCsvArchivePath(string destFolder) => string.Empty;
    }

    // Reports a successful repair without touching a real database, so the safety-backup branch can be tested
    // independently of any engine. CheckIntegrity is not exercised by the repair path.
    private sealed class StubMaintenanceProvider : IMaintenanceProvider
    {
        public Task<MaintenanceCheckResult> CheckIntegrityAsync(IProgress<MaintenanceStep>? progress, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<MaintenanceRepairResult> OptimizeAndRepairAsync(IProgress<MaintenanceStep>? progress, CancellationToken ct)
            => Task.FromResult(new MaintenanceRepairResult(true, null, 0, 0, null));
    }
}
