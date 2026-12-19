using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using BookDB.Data;
using BookDB.Data.Interfaces;
using BookDB.Models.Configuration;
using BookDB.Models.Results;
using Serilog;

namespace BookDB.Logic.Library;

public sealed class DatabaseMaintenanceService : IDatabaseMaintenanceService
{
    /// <summary>The folder beside <c>config.json</c> that holds the safety backups taken before a repair.</summary>
    internal const string SafetyBackupFolderName = MaintenanceBackupFolder.Name;

    /// <summary>How many safety backups the folder keeps; a new one removes the oldest beyond this.</summary>
    internal const int SafetyBackupsKept = 5;

    private const string SafetyBackupPrefix = "bookdb-maintenance-safety-";

    private readonly IMaintenanceProvider _provider;
    private readonly IBackupService _backupService;
    private readonly AppSettings _appSettings;
    private readonly TextNormalizationPass _textNormalization;
    private readonly LibraryCurrencies _currencies;

    public DatabaseMaintenanceService(
        IMaintenanceProvider provider, IBackupService backupService, AppSettings appSettings,
        TextNormalizationPass textNormalization, LibraryCurrencies currencies)
    {
        _provider = provider;
        _backupService = backupService;
        _appSettings = appSettings;
        _textNormalization = textNormalization;
        _currencies = currencies;
    }

    public Task<MaintenanceCheckResult> CheckIntegrityAsync(
        CancellationToken ct = default, IProgress<MaintenanceStep>? progress = null)
        => _provider.CheckIntegrityAsync(progress, ct);

    public async Task<MaintenanceRepairResult> OptimizeAndRepairAsync(
        CancellationToken ct = default, IProgress<MaintenanceStep>? progress = null,
        IProgress<string>? safetyBackupReport = null)
    {
        string safetyBackupPath;
        try
        {
            safetyBackupPath = await TakeSafetyBackupAsync(progress, safetyBackupReport, ct);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "DatabaseMaintenanceService: safety backup before optimize/repair failed");
            return new MaintenanceRepairResult(false, null, 0, 0, ex.Message);
        }

        var result = await _provider.OptimizeAndRepairAsync(progress, ct);
        return result with { SafetyBackupPath = safetyBackupPath };
    }

    public async Task<TextNormalizationResult> NormalizeTextAsync(
        CancellationToken cancellationToken = default, IProgress<MaintenanceStep>? progress = null,
        IProgress<string>? safetyBackupReport = null)
    {
        string safetyBackupPath;
        try
        {
            safetyBackupPath = await TakeSafetyBackupAsync(progress, safetyBackupReport, cancellationToken);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "DatabaseMaintenanceService: safety backup before text normalization failed");
            return new TextNormalizationResult(false, null, ex.Message);
        }

        progress?.Report(MaintenanceStep.NormalizingText);
        try
        {
            var result = await _textNormalization.RunAsync(cancellationToken);
            return result with { SafetyBackupPath = safetyBackupPath };
        }
        catch (Exception ex)
        {
            Log.Error(ex, "DatabaseMaintenanceService: text normalization failed; its transaction was rolled back");
            return new TextNormalizationResult(false, safetyBackupPath, ex.Message);
        }
    }

    public Task<IReadOnlyList<LibraryCurrency>> GetCurrenciesAsync(CancellationToken cancellationToken = default)
        => _currencies.ListAsync(cancellationToken);

    public Task<PriceChangeResult> RelabelCurrencyAsync(
        string from, string to, CancellationToken cancellationToken = default,
        IProgress<string>? safetyBackupReport = null)
        => ChangePricesAsync("currency relabel", () => _currencies.RelabelAsync(from, to, cancellationToken),
            safetyBackupReport, cancellationToken);

    public Task<int> CountZeroPricesAsync(CancellationToken cancellationToken = default)
        => _currencies.CountZeroPricesAsync(cancellationToken);

    public Task<PriceChangeResult> ClearZeroPricesAsync(
        CancellationToken cancellationToken = default, IProgress<string>? safetyBackupReport = null)
        => ChangePricesAsync("clearing zero prices", () => _currencies.ClearZeroPricesAsync(cancellationToken),
            safetyBackupReport, cancellationToken);

    private async Task<PriceChangeResult> ChangePricesAsync(
        string action, Func<Task<int>> change, IProgress<string>? safetyBackupReport, CancellationToken cancellationToken)
    {
        string safetyBackupPath;
        try
        {
            safetyBackupPath = await TakeSafetyBackupAsync(progress: null, safetyBackupReport, cancellationToken);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "DatabaseMaintenanceService: safety backup before {Action} failed", action);
            return new PriceChangeResult(false, null, ex.Message);
        }

        try
        {
            return new PriceChangeResult(true, safetyBackupPath, null, await change());
        }
        catch (Exception ex)
        {
            Log.Error(ex, "DatabaseMaintenanceService: {Action} failed; its transaction was rolled back", action);
            return new PriceChangeResult(false, safetyBackupPath, ex.Message);
        }
    }

    // A maintenance op must never be what loses data, so each one that writes takes this first. It is
    // provider-neutral, so it stays here rather than in the provider. Independent of the user's auto-backup
    // folder so it works even when none is configured, and never in the temp directory, which any cleaner may
    // empty.
    private async Task<string> TakeSafetyBackupAsync(
        IProgress<MaintenanceStep>? progress, IProgress<string>? safetyBackupReport, CancellationToken cancellationToken)
    {
        progress?.Report(MaintenanceStep.SafetyBackup);
        var safetyFolder = SafetyBackupFolder();
        Directory.CreateDirectory(safetyFolder);
        var stamp = DateTime.Now.ToString("yyyy-MM-dd-HHmmss", CultureInfo.InvariantCulture);
        var fileName = $"{SafetyBackupPrefix}{stamp}.zip";
        // Two maintenance actions within one second would otherwise ask for the same file, and the backup refuses
        // to overwrite one.
        for (var attempt = 2; File.Exists(Path.Combine(safetyFolder, fileName)); attempt++)
            fileName = $"{SafetyBackupPrefix}{stamp}-{attempt}.zip";
        // A remote backend has no file-format backup — fall back to the engine-neutral CSV archive
        // (mirrors the auto-backup path), so maintenance works on PostgreSQL too.
        var safetyBackupPath = _backupService.SupportsFileBackup
            ? await _backupService.BackupSqliteAsync(safetyFolder, cancellationToken, explicitFileName: fileName, isSafetyBackup: true)
            : await _backupService.BackupCsvArchiveAsync(safetyFolder, cancellationToken, explicitFileName: fileName, isSafetyBackup: true);
        // Report the location now (in step order, right after the "creating a safety backup" step) rather
        // than leaving the UI to print it last from the result.
        safetyBackupReport?.Report(safetyBackupPath);
        PruneSafetyBackups(safetyFolder, safetyBackupPath);
        return safetyBackupPath;
    }

    /// <summary>
    /// Beside <c>config.json</c>, which is the per-user data folder (or <c>--data-dir</c>): durable, and it
    /// follows the install rather than whichever library is open, like the companion folder.
    /// </summary>
    private string SafetyBackupFolder()
    {
        var configPath = _appSettings.ConfigPath
            ?? throw new InvalidOperationException("No data folder is configured for the safety backup.");
        return Path.Combine(Path.GetDirectoryName(Path.GetFullPath(configPath))!, SafetyBackupFolderName);
    }

    /// <summary>
    /// Keeps the newest <see cref="SafetyBackupsKept"/> safety backups. Runs only once the new one is written,
    /// never removes it, and touches nothing but files named as safety backups.
    /// </summary>
    private static void PruneSafetyBackups(string folder, string justWritten)
    {
        List<FileInfo> older;
        try
        {
            older = new DirectoryInfo(folder)
                .EnumerateFiles($"{SafetyBackupPrefix}*.zip")
                .Where(file => !string.Equals(file.FullName, Path.GetFullPath(justWritten), StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(file => file.LastWriteTimeUtc)
                .ThenByDescending(file => file.Name, StringComparer.Ordinal)
                .Skip(SafetyBackupsKept - 1)
                .ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The new copy is written; a folder that cannot be listed is pruned by the next repair instead.
            Log.Warning("DatabaseMaintenanceService: could not list old safety backups in {Folder}: {Reason}",
                folder, ex.Message);
            return;
        }

        foreach (var file in older)
        {
            try
            {
                file.Delete();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // A copy that cannot go yet is retried by the next repair; it must not fail this one.
                Log.Warning("DatabaseMaintenanceService: could not remove old safety backup {File}: {Reason}",
                    file.Name, ex.Message);
            }
        }
    }
}
