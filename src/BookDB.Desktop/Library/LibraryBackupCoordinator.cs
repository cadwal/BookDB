using System;
using System.IO;
using System.Threading.Tasks;
using BookDB.Data.Interfaces;
using BookDB.Data.MySql;
using BookDB.Data.PostgreSQL;
using BookDB.Desktop.Shell;
using BookDB.Desktop.Startup;
using BookDB.Desktop.Windows;
using BookDB.Logic.Library;
using BookDB.Logic.Lookups;
using BookDB.Models.Configuration;
using BookDB.Models.Interfaces;
using BookDB.Models.Results;
using Serilog;

namespace BookDB.Desktop.Library;

/// <summary>
/// The window's Backup and Restore flows: choosing a format and destination, running the backup behind a
/// progress window, and restoring a SQLite file or CSV archive, each with its confirmations.
/// </summary>
public class LibraryBackupCoordinator
{
    private readonly IWindowService _windowService;
    private readonly IFilePickerService _filePickerService;
    private readonly IBackupService _backupService;
    private readonly ISettingsService _settingsService;
    private readonly IApplicationRestartService _restartService;
    private readonly IConnectionHealthMonitor _connectionMonitor;
    private readonly IConnectionFailureClassifier _connectionClassifier;
    private readonly ICsvArchiveRestoreService _csvRestore;
    private readonly IBootstrapConfigService _bootstrapConfig;
    private readonly AppSettings _appSettings;
    private readonly IMigrationTargetBuilder _targetBuilder;
    private readonly ISecretStore _secretStore;

    public LibraryBackupCoordinator(
        IWindowService windowService,
        IFilePickerService filePickerService,
        IBackupService backupService,
        ISettingsService settingsService,
        IApplicationRestartService restartService,
        IConnectionHealthMonitor connectionMonitor,
        IConnectionFailureClassifier connectionClassifier,
        ICsvArchiveRestoreService csvRestore,
        IBootstrapConfigService bootstrapConfig,
        AppSettings appSettings,
        IMigrationTargetBuilder targetBuilder,
        ISecretStore secretStore)
    {
        _windowService = windowService;
        _filePickerService = filePickerService;
        _backupService = backupService;
        _settingsService = settingsService;
        _restartService = restartService;
        _connectionMonitor = connectionMonitor;
        _connectionClassifier = connectionClassifier;
        _csvRestore = csvRestore;
        _bootstrapConfig = bootstrapConfig;
        _appSettings = appSettings;
        _targetBuilder = targetBuilder;
        _secretStore = secretStore;
    }

    public async Task BackupAsync()
    {
        // One entry point mirroring the single Restore item: pick the format (defaulting to the configured
        // auto-backup format), then branch with the same capability fallback the auto-backup uses — a remote
        // backend has no file backup, so the SQLite choice resolves to the CSV archive.
        var configFormat = await _settingsService.GetAsync("AutoBackup.Format") ?? BackupFormatDialogViewModel.SqliteFormat;
        var defaultFolder = await BackupFolderSettings.GetManualAsync(_settingsService) ?? string.Empty;
        var chosen = await _windowService.ShowBackupFormatDialogAsync(_backupService.SupportsFileBackup, configFormat, defaultFolder);
        if (chosen is null)
            return;
        var (format, folder) = chosen.Value;
        await _settingsService.SetAsync(BackupFolderSettings.ManualKey, folder);

        if (format == BackupFormatDialogViewModel.CsvFormat || !_backupService.SupportsFileBackup)
            await BackupCoreAsync(
                folder,
                Localization.Resources.Backup_Header_CsvArchive,
                "Backup (CSV Archive)",
                _backupService.GetCandidateCsvArchivePath,
                (f, progress, fileName) => _backupService.BackupCsvArchiveAsync(f, progress: BackupProgressLocalizer.Localizing(progress), explicitFileName: fileName));
        else
            await BackupCoreAsync(
                folder,
                Localization.Resources.Backup_Header_Sqlite,
                "Backup (SQLite)",
                _backupService.GetCandidateSqlitePath,
                (f, progress, fileName) => _backupService.BackupSqliteAsync(f, progress: BackupProgressLocalizer.Localizing(progress), explicitFileName: fileName));
    }

    private async Task BackupCoreAsync(
        string folder,
        string progressLabel,
        string logContext,
        Func<string, string> getCandidatePath,
        Func<string, IProgress<string>?, string?, Task<string>> performBackup)
    {
        try
        {
            var candidatePath = getCandidatePath(folder);
            string? explicitFileName = null;
            if (File.Exists(candidatePath))
            {
                var choice = await _windowService.ShowBackupConflictAsync(candidatePath);
                if (choice == BackupConflictChoice.Cancel) return;
                if (choice == BackupConflictChoice.Overwrite)
                    explicitFileName = Path.GetFileName(candidatePath);
            }

            var progress = _windowService.ShowProgressWindow(progressLabel);
            string writtenPath;
            // Run off the UI thread so the progress window can paint: the SQLite backup does its WAL-flush /
            // file-copy / zip synchronously, which would otherwise block the UI thread and leave the just-shown
            // window unpainted (transparent) until it closes. Progress reports marshal back via Progress<T>.
            try { writtenPath = await Task.Run(() => performBackup(folder, progress, explicitFileName)); }
            finally { progress.Close(); }

            _ = _windowService.ShowInfoAsync(string.Format(Localization.Resources.Backup_Saved, Path.GetFileName(writtenPath)));
        }
        catch (Exception ex)
        {
            Log.Error(ex, "{Context} failed", logContext);
            // A connection loss is surfaced on the status indicator; otherwise show the backup-failed dialog.
            if (!_connectionMonitor.ReportIfConnectionLoss(_connectionClassifier, ex))
                _ = _windowService.ShowInfoAsync(string.Format(Localization.Resources.Backup_Failed, ex.Message));
        }
    }

    public async Task RestoreAsync()
    {
        try
        {
            var backupZipPath = await _filePickerService.PickFileAsync(Localization.Resources.FilePicker_SelectBackupFile, [".zip"]);
            if (string.IsNullOrEmpty(backupZipPath))
                return;

            var kind = RestoreArchiveInspector.Detect(backupZipPath);
            if (kind == RestoreArchiveKind.Unknown)
            {
                _ = _windowService.ShowInfoAsync(Localization.Resources.Restore_UnknownFormat);
                return;
            }

            // Safety backup is mandatory — cannot be skipped.
            var safetyConfirmed = await _windowService.ShowConfirmAsync(
                Localization.Resources.Restore_Confirm_Title,
                Localization.Resources.Restore_Confirm_Body);
            if (safetyConfirmed != true)
                return;

            var safetyFolder = await _filePickerService.PickFolderAsync(Localization.Resources.FilePicker_ChooseSafetyBackupLocation);
            if (string.IsNullOrEmpty(safetyFolder))
                return;

            if (kind == RestoreArchiveKind.SqliteFile)
                await RestoreSqliteFileAsync(backupZipPath, safetyFolder);
            else
                await RestoreCsvArchiveAsync(backupZipPath, safetyFolder);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Restore failed");
            _ = _windowService.ShowInfoAsync(string.Format(Localization.Resources.Restore_Failed, ex.Message));
        }
    }

    // A SQLite file backup replaces the local database file; it cannot be applied to a remote backend.
    private async Task RestoreSqliteFileAsync(string backupZipPath, string safetyFolder)
    {
        if (_appSettings.Backend != DatabaseBackend.Sqlite)
        {
            _ = _windowService.ShowInfoAsync(Localization.Resources.Restore_SqliteIntoRemote);
            return;
        }

        var restoreConfirmed = await _windowService.ShowConfirmAsync(
            Localization.Resources.Restore_Replace_Title,
            Localization.Resources.Restore_Replace_Body);
        if (restoreConfirmed != true || !await _restartService.PrepareLibraryChangeAsync())
            return;

        var progress = _windowService.ShowProgressWindow(Localization.Resources.Restore_Header);
        try { await _backupService.RestoreAsync(backupZipPath, safetyFolder, progress: BackupProgressLocalizer.Localizing(progress)); }
        finally { progress.Close(); }

        await _windowService.ShowConfirmAsync(Localization.Resources.Restore_Complete_Title, Localization.Resources.Restore_Complete_Body);
        await _restartService.RestartAsync(ShutdownLibraryWork.Nothing);
    }

    // A CSV archive is imported into the active backend, or — when the backup names a different PostgreSQL server —
    // directly into that server, so the restored data lands where the backup's connection points.
    private async Task RestoreCsvArchiveAsync(string backupZipPath, string safetyFolder)
    {
        var archivedConfig = RestoreArchiveInspector.ReadConfig(backupZipPath);

        IMigrationTarget? directTarget = null;
        if (DescribeArchivedRemoteTarget(archivedConfig) is { } archivedTarget)
        {
            var choice = await _windowService.ShowRestoreTargetAsync(archivedTarget.Description);
            if (choice == RestoreTargetChoice.Cancel)
                return;
            if (choice == RestoreTargetChoice.Archived)
            {
                var password = _secretStore.Get(archivedTarget.AccountKey);
                if (string.IsNullOrEmpty(password))
                {
                    _ = _windowService.ShowInfoAsync(Localization.Resources.Restore_NoCredentialsForTarget);
                    return;
                }
                directTarget = await _targetBuilder.BuildAsync(
                    archivedTarget.Backend, archivedTarget.ConnectionStringFor(password));
            }
        }

        try
        {
            // A restore replaces the current library (the archive's preserved keys can't merge onto existing
            // rows); combining libraries is the Import feature's job.
            var confirmReplace = await _windowService.ShowConfirmAsync(
                Localization.Resources.Restore_Replace_Title, Localization.Resources.Restore_Replace_Body);
            if (confirmReplace != true || !await _restartService.PrepareLibraryChangeAsync())
                return;

            var progress = _windowService.ShowProgressWindow(Localization.Resources.Restore_Header);
            RestoreResult result;
            try
            {
                var migrationProgress = new Progress<MigrationProgress>(p => progress.Report(DescribeRestoreProgress(p)));
                var target = directTarget is null ? null
                    : new RestoreTargetServices(directTarget.Factory, directTarget.Resync, directTarget.Backup);
                result = await _csvRestore.RestoreAsync(
                    backupZipPath, safetyFolder, progress: migrationProgress, target: target);
            }
            finally { progress.Close(); }

            if (result.Data.Outcome != MigrationOutcome.Completed)
            {
                _ = _windowService.ShowInfoAsync(string.Format(Localization.Resources.Restore_Failed, result.Data.ErrorMessage ?? string.Empty));
                return;
            }

            var confirm = new RestoreConfirmationViewModel(archivedConfig ?? new BootstrapConfig(), _bootstrapConfig, _restartService);
            if (directTarget is not null)
            {
                // The data was restored into the archived server — make it the active database and restart.
                await _windowService.ShowConfirmAsync(
                    Localization.Resources.Restore_Complete_Title, Localization.Resources.Restore_Complete_Body);
                await confirm.ApplyCommand.ExecuteAsync(null);
                return;
            }

            // Active-backend restore: apply preference keys, and offer (never auto-apply) the archive's backend.
            if (archivedConfig is not null && confirm.HasBackendChange)
            {
                var adopt = await _windowService.ShowConfirmAsync(
                    Localization.Resources.Restore_AdoptBackend_Title,
                    string.Format(Localization.Resources.Restore_AdoptBackend_Body, confirm.ArchivedBackendName));
                if (adopt == true)
                    await confirm.ApplyCommand.ExecuteAsync(null);
                else
                    await confirm.KeepCurrentCommand.ExecuteAsync(null);
            }
            else
            {
                // No backend change: still restart to load the restored data, but tell the user first
                // instead of restarting silently.
                await _windowService.ShowConfirmAsync(
                    Localization.Resources.Restore_Complete_Title, Localization.Resources.Restore_Complete_Body);
                await confirm.KeepCurrentCommand.ExecuteAsync(null);
            }
        }
        finally
        {
            if (directTarget is not null)
                await directTarget.DisposeAsync();
        }
    }

    // A remote server the archive came from, offered as an alternative restore destination. The password is fetched
    // lazily so the connection string is only assembled once the user has chosen the archived server.
    private sealed record ArchivedRestoreTarget(
        DatabaseBackend Backend, string Description, string AccountKey, Func<string, string> ConnectionStringFor);

    // The backup can be restored into the server it came from when its config names a remote host that is not already
    // the active database.
    private ArchivedRestoreTarget? DescribeArchivedRemoteTarget(BootstrapConfig? config)
    {
        if (config is null || !Enum.TryParse(config.Backend, ignoreCase: true, out DatabaseBackend backend))
            return null;

        var current = _bootstrapConfig.Load();
        Enum.TryParse(current.Backend, ignoreCase: true, out DatabaseBackend currentBackend);

        switch (backend)
        {
            case DatabaseBackend.PostgreSql:
            {
                var options = config.Postgres;
                if (string.IsNullOrWhiteSpace(options.Host)
                    || (currentBackend == DatabaseBackend.PostgreSql && current.Postgres.AccountKey == options.AccountKey))
                    return null;
                return new ArchivedRestoreTarget(
                    DatabaseBackend.PostgreSql, $"{options.Host}/{options.Database}", options.AccountKey,
                    password => PostgresConnectionStringFactory.Build(options, password));
            }
            case DatabaseBackend.MySql:
            {
                var options = config.MySql;
                if (string.IsNullOrWhiteSpace(options.Host)
                    || (currentBackend == DatabaseBackend.MySql && current.MySql.AccountKey == options.AccountKey))
                    return null;
                return new ArchivedRestoreTarget(
                    DatabaseBackend.MySql, $"{options.Host}/{options.Database}", options.AccountKey,
                    password => MySqlConnectionStringFactory.Build(options, password));
            }
            default:
                return null;
        }
    }

    private static string DescribeRestoreProgress(MigrationProgress p)
    {
        // Show a running count while a table imports (and per-batch for images), and its final tally when it
        // completes, so the window keeps moving instead of only flashing completed tables.
        if (p.Phase == MigrationPhase.Copying && p.Table is { } table && Localization.MigrationText.TryDescribe(table, out var label))
            return p.Total > 0 && p.Copied < p.Total
                ? string.Format(Localization.Resources.MoveLibrary_Progress_TableRunning, label, p.Copied, p.Total)
                : string.Format(Localization.Resources.MoveLibrary_Progress_Table, label, p.Total);
        return Localization.MigrationText.Describe(p.Phase);
    }
}
