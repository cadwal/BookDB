using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using BookDB.Data.Sqlite;
using BookDB.TestSupport;
using DbUp.Engine;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace BookDB.Data.Tests;

/// <summary>
/// A script that fails partway cannot be rolled back on SQLite, so the upgrade copies the library first.
/// The scripts here are test-only and run after the real ones have built the schema and the journal.
/// </summary>
public sealed class SqliteUpgradeCopyTests : IDisposable
{
    private readonly List<string> _databasePaths = [];
    private readonly List<string> _copyFolders = [];

    private static readonly SqlScript CreateProbe = new(
        "V900_CreateProbe.sql",
        "CREATE TABLE UpgradeProbe (Id INTEGER PRIMARY KEY, Name TEXT NOT NULL);" +
        "INSERT INTO UpgradeProbe (Id, Name) VALUES (1, 'before');");

    private static readonly SqlScript RewriteThenFail = new(
        "V901_RewriteProbe.sql",
        "UPDATE UpgradeProbe SET Name = 'rewritten';" +
        "INSERT INTO TableThatDoesNotExist (Id) VALUES (1);");

    private static SqliteDbUpRunner Runner(string connectionString, string folder, params SqlScript[] scripts) =>
        new(connectionString, NullLogger<DatabaseStartupService>.Instance, folder, scripts);

    private static Task RunAsync(SqliteDbUpRunner runner) =>
        runner.RunAsync(new Progress<(int applied, int total)>(), TestContext.Current.CancellationToken);

    public void Dispose()
    {
        foreach (var path in _databasePaths)
            SqliteTestDatabase.Delete(path);
        foreach (var copy in _copyFolders.Where(Directory.Exists).SelectMany(folder => Directory.GetFiles(folder)))
            SqliteTestDatabase.Delete(copy);
    }

    private string NewCopyFolder()
    {
        var folder = TestTemp.NewPath(".upgrade-copies");
        _copyFolders.Add(folder);
        return folder;
    }

    private string NewDatabasePath()
    {
        var path = TestTemp.NewPath(".db");
        _databasePaths.Add(path);
        return path;
    }

    private async Task<(string ConnectionString, string Folder)> LibraryWithJournalAsync()
    {
        var connectionString = $"Data Source={NewDatabasePath()}";
        var runner = new SqliteDbUpRunner(connectionString, NullLogger<DatabaseStartupService>.Instance);
        await RunAsync(runner);
        return (connectionString, NewCopyFolder());
    }

    private static string Scalar(string connectionString, string sql)
    {
        using var connection = new SqliteConnection($"{connectionString};Pooling=False");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return Convert.ToString(command.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture)!;
    }

    private static IReadOnlyList<string> Copies(string folder) =>
        Directory.Exists(folder) ? Directory.GetFiles(folder, "pre-upgrade-*.db") : [];

    [Fact]
    public async Task AFailedUpgrade_NamesACopyHoldingTheLibraryFromJustBefore()
    {
        var (connectionString, folder) = await LibraryWithJournalAsync();
        await RunAsync(Runner(connectionString, folder, CreateProbe));
        Directory.Delete(folder, recursive: true);

        var failure = await Assert.ThrowsAsync<DatabaseUpgradeFailedException>(
            () => RunAsync(Runner(connectionString, folder, CreateProbe, RewriteThenFail)));

        Assert.Equal(DatabaseUpgradeFailure.MigrationFailed, failure.Failure);
        var copy = Assert.Single(Copies(folder));
        Assert.Equal(copy, failure.PreUpgradeCopyPath);
        var copyConnectionString = $"Data Source={copy};Mode=ReadOnly";
        Assert.Equal("before", Scalar(copyConnectionString, "SELECT Name FROM UpgradeProbe WHERE Id = 1"));
        Assert.Equal("rewritten", Scalar(connectionString, "SELECT Name FROM UpgradeProbe WHERE Id = 1"));
        Assert.Equal("ok", Scalar(copyConnectionString, "PRAGMA integrity_check"));
    }

    private static string LatestShippedVersion() =>
        typeof(SqliteDbUpRunner).Assembly.GetManifestResourceNames()
            .Where(name => name.EndsWith(".sql", StringComparison.Ordinal))
            .Select(name => name.Split('.')[^2].Split('_')[0])
            .Max(StringComparer.Ordinal)!;

    [Fact]
    public async Task TheCopysName_SaysWhichVersionsTheUpgradeWentBetween()
    {
        var (connectionString, folder) = await LibraryWithJournalAsync();

        await RunAsync(Runner(connectionString, folder, CreateProbe));

        var name = Path.GetFileName(Assert.Single(Copies(folder)));
        Assert.EndsWith($"-{LatestShippedVersion()}-V900.db", name, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ASuccessfulUpgradeWithPendingScripts_AlsoLeavesACopy()
    {
        var (connectionString, folder) = await LibraryWithJournalAsync();

        await RunAsync(Runner(connectionString, folder, CreateProbe));

        var copy = Assert.Single(Copies(folder));
        Assert.Equal("0", Scalar($"Data Source={copy};Mode=ReadOnly",
            "SELECT COUNT(*) FROM sqlite_master WHERE name = 'UpgradeProbe'"));
    }

    private static string[] OlderCopies(string folder, int count)
    {
        Directory.CreateDirectory(folder);
        var copies = Enumerable.Range(1, count)
            .Select(day => Path.Combine(folder, $"pre-upgrade-202001{day:00}-120000-V001-V002.db")).ToArray();
        foreach (var copy in copies)
            File.WriteAllText(copy, string.Empty);
        return copies;
    }

    [Fact]
    public async Task ASuccessfulUpgrade_KeepsTheFiveLatestCopies_AndTouchesNoOtherFile()
    {
        var (connectionString, folder) = await LibraryWithJournalAsync();
        var older = OlderCopies(folder, 6);
        var safetyBackup = Path.Combine(folder, "safety-backup.zip");
        await File.WriteAllTextAsync(safetyBackup, string.Empty, TestContext.Current.CancellationToken);

        await RunAsync(Runner(connectionString, folder, CreateProbe));

        var kept = Copies(folder);
        Assert.Equal(5, kept.Count);
        Assert.Equal(older[2..], kept.Where(older.Contains).Order(StringComparer.Ordinal));
        Assert.True(File.Exists(safetyBackup));
    }

    [Fact]
    public async Task AFailedUpgrade_RemovesNoCopy()
    {
        var (connectionString, folder) = await LibraryWithJournalAsync();
        var older = OlderCopies(folder, 6);

        await Assert.ThrowsAsync<DatabaseUpgradeFailedException>(
            () => RunAsync(Runner(connectionString, folder, RewriteThenFail)));

        Assert.Equal(older.Length + 1, Copies(folder).Count);
    }

    [Fact]
    public async Task WithNothingPending_NoCopyIsTaken()
    {
        var (connectionString, folder) = await LibraryWithJournalAsync();

        await RunAsync(new SqliteDbUpRunner(
            connectionString, NullLogger<DatabaseStartupService>.Instance, folder));

        Assert.Empty(Copies(folder));
        Assert.False(Directory.Exists(folder));
    }

    [Fact]
    public async Task AFreshLibrary_IsBuiltWithNoCopy()
    {
        var folder = NewCopyFolder();
        var connectionString = $"Data Source={NewDatabasePath()}";

        await RunAsync(new SqliteDbUpRunner(
            connectionString, NullLogger<DatabaseStartupService>.Instance, folder));

        Assert.Equal("wal", Scalar(connectionString, "PRAGMA journal_mode"));
        Assert.Equal("1", Scalar(connectionString, "SELECT COUNT(*) FROM sqlite_master WHERE name = 'Book'"));
        Assert.Empty(Copies(folder));
    }

    [Fact]
    public async Task WhenTheCopyCannotBeWritten_NoScriptRuns()
    {
        var (connectionString, _) = await LibraryWithJournalAsync();
        var folderThatIsAFile = TestTemp.NewPath(".not-a-folder");
        await File.WriteAllTextAsync(folderThatIsAFile, "occupied", TestContext.Current.CancellationToken);

        var failure = await Assert.ThrowsAsync<DatabaseUpgradeFailedException>(
            () => RunAsync(Runner(connectionString, folderThatIsAFile, CreateProbe)));

        Assert.Equal(DatabaseUpgradeFailure.CopyNotWritten, failure.Failure);
        Assert.Equal(folderThatIsAFile, failure.FolderPath);
        Assert.Null(failure.PreUpgradeCopyPath);
        Assert.Equal("0", Scalar(connectionString,
            "SELECT COUNT(*) FROM sqlite_master WHERE name = 'UpgradeProbe'"));
    }
}
