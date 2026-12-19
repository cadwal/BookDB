using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using BookDB.Data.Interfaces;
using DbUp;
using DbUp.Engine;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;

namespace BookDB.Data.Sqlite;

/// <summary>
/// Applies the embedded SQLite migration script set via DbUp. Scans only this assembly, so its scripts
/// can never run against another engine. Before it applies a script to a library that has been upgraded
/// before, it copies the library, because a script that fails partway cannot be rolled back: DbUp's
/// transaction mode is not used, since the first script sets <c>journal_mode = WAL</c>, which SQLite refuses
/// inside a transaction.
/// </summary>
public sealed partial class SqliteDbUpRunner : IDbUpRunner
{
    private const string CopyPrefix = "pre-upgrade-";
    private const int CopiesKept = 5;

    private readonly string _connectionString;
    private readonly ILogger<DatabaseStartupService> _logger;
    private readonly string? _preUpgradeFolder;
    private readonly IReadOnlyList<SqlScript>? _scripts;

    // preUpgradeFolder: where the copy goes; when null, maintenance-backups beside the database file.
    public SqliteDbUpRunner(string connectionString, ILogger<DatabaseStartupService> logger, string? preUpgradeFolder = null)
        : this(connectionString, logger, preUpgradeFolder, scripts: null)
    {
    }

    internal SqliteDbUpRunner(
        string connectionString,
        ILogger<DatabaseStartupService> logger,
        string? preUpgradeFolder,
        IReadOnlyList<SqlScript>? scripts)
    {
        _connectionString = connectionString;
        _logger = logger;
        _preUpgradeFolder = preUpgradeFolder;
        _scripts = scripts;
    }

    public async Task RunAsync(IProgress<(int applied, int total)> progress, CancellationToken ct)
    {
        var dbPath = ParseDbPath(_connectionString);
        if (!string.IsNullOrEmpty(dbPath))
        {
            var dir = Path.GetDirectoryName(dbPath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }
        }

        var builder = SqliteExtensions.SqliteDatabase(
            DeployChanges.To,
            _connectionString);
        builder = _scripts is null
            ? builder.WithScriptsEmbeddedInAssembly(
                Assembly.GetAssembly(typeof(SqliteDbUpRunner))!,
                name => name.Contains(".Migrations."))
            : builder.WithScripts(_scripts);
        var upgrader = builder
            .LogTo(new SerilogDbUpLog(_logger))
            .Build();

        var pending = upgrader.GetScriptsToExecute();
        var pendingCount = pending.Count;
        progress.Report((0, pendingCount));

        string? copyPath = null;
        if (pendingCount > 0 && !string.IsNullOrEmpty(dbPath) && File.Exists(dbPath))
        {
            var executed = upgrader.GetExecutedScripts();
            if (executed.Count > 0)
            {
                copyPath = await Task.Run(
                    () => CopyBeforeUpgrade(dbPath, VersionOf(executed[^1]), VersionOf(pending[^1].Name)), ct);
            }
        }

        // PerformUpgrade is synchronous and CPU/IO-bound. Run it off the calling thread so the splash
        // screen (which lives on the UI thread) keeps animating while migrations apply.
        var result = await Task.Run(() => upgrader.PerformUpgrade(), ct);
        if (!result.Successful)
        {
            throw new DatabaseUpgradeFailedException(
                DatabaseUpgradeFailure.MigrationFailed, copyPath, folderPath: null, result.Error);
        }

        if (copyPath is not null)
            PruneCopies(Path.GetDirectoryName(copyPath)!);

        progress.Report((pendingCount, pendingCount));

        _logger.LogWarning(
            "Database migration complete — {ScriptsExecuted} script(s) applied",
            result.Scripts.Count());
    }

    private string CopyBeforeUpgrade(string dbPath, string fromVersion, string toVersion)
    {
        var folder = _preUpgradeFolder
            ?? Path.Combine(Path.GetDirectoryName(Path.GetFullPath(dbPath))!, MaintenanceBackupFolder.Name);
        try
        {
            Directory.CreateDirectory(folder);
            var stamp = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
            var copyPath = Path.Combine(folder, $"{CopyPrefix}{stamp}-{fromVersion}-{toVersion}.db");

            // VACUUM INTO reads a consistent snapshot through the library's own connection, WAL included,
            // so the copy needs no model: it is taken from the old schema as it stands.
            using var connection = new SqliteConnection(_connectionString);
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "VACUUM INTO $path";
            command.Parameters.AddWithValue("$path", copyPath);
            command.ExecuteNonQuery();

            _logger.LogWarning("Copied the library to {CopyPath} before upgrading it", copyPath);
            return copyPath;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SqliteException)
        {
            throw new DatabaseUpgradeFailedException(
                DatabaseUpgradeFailure.CopyNotWritten, preUpgradeCopyPath: null, folder, ex);
        }
    }

    // Only after an upgrade that succeeded, so the copy from before a failed attempt outlives the retries. The names
    // open with the time the copy was taken, so their order is the copies' age.
    private void PruneCopies(string folder)
    {
        try
        {
            var older = Directory.GetFiles(folder, $"{CopyPrefix}*.db")
                .OrderByDescending(Path.GetFileName, StringComparer.Ordinal)
                .Skip(CopiesKept);
            foreach (var copy in older)
                File.Delete(copy);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The library is upgraded; a copy that cannot go yet goes after the next upgrade.
            _logger.LogWarning("Could not remove old pre-upgrade copies in {Folder}: {Reason}", folder, ex.Message);
        }
    }

    private static string VersionOf(string scriptName)
    {
        var match = ScriptVersion().Match(scriptName);
        return match.Success ? match.Groups[1].Value : "unversioned";
    }

    [GeneratedRegex(@"(?:^|\.)(V\d+)_")]
    private static partial Regex ScriptVersion();

    private static string ParseDbPath(string connectionString)
    {
        foreach (var part in connectionString.Split(';'))
        {
            var trimmed = part.Trim();
            if (trimmed.StartsWith("Data Source=", StringComparison.OrdinalIgnoreCase))
            {
                return trimmed.Substring("Data Source=".Length);
            }
        }

        return string.Empty;
    }
}
