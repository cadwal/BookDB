using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using BookDB.Desktop.Startup;
using BookDB.Desktop.Library;
using BookDB.Desktop.Localization;
using BookDB.Logic.Library;
using BookDB.Logic.Lookups;
using BookDB.Models.Interfaces;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Serilog;

namespace BookDB.Desktop.Settings;

public sealed partial class SettingsAdvancedTabViewModel : ObservableObject
{
    private readonly ISettingsService _settingsService;
    private readonly IFilePickerService _filePickerService;
    private readonly IBootstrapConfigService _bootstrapConfig;
    private readonly AppDataLocation _location;

    private string _loadedLogLevel = "Normal";

    /// <summary>True when the user picked a log level different from the one loaded — a restart-requiring change.</summary>
    public bool LogLevelChanged => SelectedLogLevel is not null && SelectedLogLevel.Value != _loadedLogLevel;

    private readonly bool _supportsFileBackup;

    [ObservableProperty]
    private bool _autoBackupEnabled;

    [ObservableProperty]
    private string _autoBackupFormat = "SQLite";

    [ObservableProperty]
    private string _autoBackupFolder = string.Empty;

    public IReadOnlyList<string> BackupFormats { get; } = ["SQLite", "CsvArchive"];

    /// <summary>Shown on a remote backend that can't do a file backup, so the constraint is visible regardless of
    /// the selected format — a SQLite auto-backup there falls back to CSV.</summary>
    public bool ShowRemoteBackupNote => !_supportsFileBackup;

    [ObservableProperty]
    private LogLevelOption? _selectedLogLevel;

    public ObservableCollection<LogLevelOption> AvailableLogLevels { get; } =
    [
        new LogLevelOption("Normal",  Resources.Settings_Advanced_Logging_Level_Normal),
        new LogLevelOption("Verbose", Resources.Settings_Advanced_Logging_Level_Verbose),
    ];

    public SettingsAdvancedTabViewModel(
        ISettingsService settingsService,
        IFilePickerService filePickerService,
        IBootstrapConfigService bootstrapConfig,
        AppDataLocation location,
        bool supportsFileBackup)
    {
        _settingsService = settingsService;
        _filePickerService = filePickerService;
        _bootstrapConfig = bootstrapConfig;
        _location = location;
        _supportsFileBackup = supportsFileBackup;
    }

    [RelayCommand]
    private async Task BrowseFolderAsync()
    {
        var folder = await _filePickerService.PickFolderAsync(Localization.Resources.FilePicker_ChooseAutoBackupDestination);
        if (!string.IsNullOrEmpty(folder))
            AutoBackupFolder = folder;
    }

    [RelayCommand]
    private void OpenLogFile()
    {
        var logPath = _location.LogPathFor(DateTime.Now);
        var target = File.Exists(logPath) ? logPath : _location.LogsFolderPath;
        try
        {
            Shell.SystemLauncher.Open(target);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "OpenLogFile: failed to open log file or folder {Target}", target);
        }
    }

    public async Task LoadAsync(CancellationToken ct = default)
    {
        try
        {
            var enabled = await _settingsService.GetAsync("AutoBackup.Enabled", ct);
            AutoBackupEnabled = enabled is not null && bool.TryParse(enabled, out var b) && b;

            AutoBackupFormat = await _settingsService.GetAsync("AutoBackup.Format", ct) ?? "SQLite";
            AutoBackupFolder = await BackupFolderSettings.GetAutomaticAsync(_settingsService, ct) ?? string.Empty;

            _loadedLogLevel = _bootstrapConfig.Load().LogLevel ?? "Normal";
            SelectedLogLevel = AvailableLogLevels.FirstOrDefault(l => l.Value == _loadedLogLevel)
                ?? AvailableLogLevels.First();
        }
        catch (Exception ex)
        {
            Log.Error(ex, "SettingsAdvancedTabViewModel: LoadAsync failed");
        }
    }

    public async Task SaveAsync(CancellationToken ct = default)
    {
        try
        {
            await _settingsService.SetAsync("AutoBackup.Enabled", AutoBackupEnabled.ToString().ToLowerInvariant(), ct);
            await _settingsService.SetAsync("AutoBackup.Format", AutoBackupFormat, ct);
            if (!string.IsNullOrWhiteSpace(AutoBackupFolder))
                await _settingsService.SetAsync(BackupFolderSettings.AutomaticKey, AutoBackupFolder, ct);

            if (SelectedLogLevel is not null)
            {
                var level = SelectedLogLevel.Value;
                _bootstrapConfig.Update(c => c.LogLevel = level);
            }
        }
        catch (Exception ex)
        {
            Log.Error(ex, "SettingsAdvancedTabViewModel: SaveAsync failed");
        }
    }
}
