using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using BookDB.Data.Interfaces;
using DbUp;
using DbUp.Engine;
using Microsoft.Extensions.Logging;

namespace BookDB.Data.MySql;

/// <summary>
/// Applies the embedded MySQL/MariaDB migration script set via DbUp. Scans only this assembly, so its scripts
/// can never run against another engine.
/// </summary>
public sealed class MySqlDbUpRunner : IDbUpRunner
{
    private readonly string _connectionString;
    private readonly ILogger<DatabaseStartupService> _logger;
    private readonly IReadOnlyList<SqlScript>? _scripts;

    public MySqlDbUpRunner(string connectionString, ILogger<DatabaseStartupService> logger)
        : this(connectionString, logger, scripts: null)
    {
    }

    internal MySqlDbUpRunner(
        string connectionString, ILogger<DatabaseStartupService> logger, IReadOnlyList<SqlScript>? scripts)
    {
        _connectionString = connectionString;
        _logger = logger;
        _scripts = scripts;
    }

    public async Task RunAsync(IProgress<(int applied, int total)> progress, CancellationToken ct)
    {
        var builder = MySqlExtensions.MySqlDatabase(
            DeployChanges.To,
            _connectionString);
        builder = _scripts is null
            ? builder.WithScriptsEmbeddedInAssembly(
                Assembly.GetAssembly(typeof(MySqlDbUpRunner))!,
                name => name.Contains(".Migrations."))
            : builder.WithScripts(_scripts);
        var upgrader = builder
            .LogTo(new SerilogDbUpLog(_logger))
            .Build();

        var pendingCount = upgrader.GetScriptsToExecute().Count;
        progress.Report((0, pendingCount));

        // PerformUpgrade is synchronous and CPU/IO-bound. Run it off the calling thread so the splash
        // screen (which lives on the UI thread) keeps animating while migrations apply.
        var result = await Task.Run(() => upgrader.PerformUpgrade(), ct);
        if (!result.Successful)
        {
            throw new DatabaseUpgradeFailedException(
                DatabaseUpgradeFailure.MigrationFailed, preUpgradeCopyPath: null, folderPath: null, result.Error);
        }

        progress.Report((pendingCount, pendingCount));

        _logger.LogWarning(
            "Database migration complete — {ScriptsExecuted} script(s) applied",
            result.Scripts.Count());
    }
}
