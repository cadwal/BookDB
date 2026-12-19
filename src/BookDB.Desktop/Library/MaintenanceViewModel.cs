using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using BookDB.Desktop.Companion;
using BookDB.Desktop.Localization;
using BookDB.Desktop.Messages;
using BookDB.Desktop.Windows;
using BookDB.Logic.Library;
using BookDB.Models.Results;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Serilog;

namespace BookDB.Desktop.Library;

/// <summary>
/// Drives the Tools → Maintenance dialog. "Run check" reports the database integrity (read-only); "Optimize &amp;
/// repair" takes a safety backup and runs safe optimizations; "Normalize text" takes one and rewrites the library's
/// text in composed form. Each runs off the UI thread and streams localized progress lines (mapped from
/// <see cref="MaintenanceStep"/> via <see cref="MaintenanceText"/>) into the log.
/// </summary>
public sealed partial class MaintenanceViewModel : ObservableObject
{
    private readonly IDatabaseMaintenanceService _maintenanceService;
    private readonly IMessenger _messenger;
    private readonly MaintenanceActivity _activity;
    private readonly IWindowService _windowService;

    /// <summary>The "Move library" section, on a tab of its own.</summary>
    public MoveLibraryViewModel MoveLibrary { get; }

    /// <summary>The currencies the library's prices carry, on a tab of their own.</summary>
    public CurrenciesViewModel Currencies { get; }

    public DevicesViewModel Devices { get; }

    public CompanionDiagnosticsViewModel Diagnostics { get; }

    /// <summary>Closes the dialog. Set by <c>WindowService</c>.</summary>
    public Action? CloseDialog { get; set; }

    /// <summary>An action is running, on this tab or another.</summary>
    public bool IsRunning => _activity.IsRunning;

    [ObservableProperty]
    private string _logText = string.Empty;

    public MaintenanceViewModel(
        IDatabaseMaintenanceService maintenanceService,
        MaintenanceActivity activity,
        MoveLibraryViewModel moveLibrary,
        CurrenciesViewModel currencies,
        DevicesViewModel devices,
        CompanionDiagnosticsViewModel diagnostics,
        IWindowService windowService,
        IMessenger messenger)
    {
        _windowService = windowService;
        _maintenanceService = maintenanceService;
        _messenger = messenger;
        _activity = activity;
        _activity.PropertyChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(IsRunning));
            RunCheckCommand.NotifyCanExecuteChanged();
            OptimizeAndRepairCommand.NotifyCanExecuteChanged();
            NormalizeTextCommand.NotifyCanExecuteChanged();
        };
        MoveLibrary = moveLibrary;
        Currencies = currencies;
        _ = Currencies.LoadAsync();
        Devices = devices;
        Devices.Load();
        Diagnostics = diagnostics;
    }

    private bool CanRun => !IsRunning;

    [RelayCommand(CanExecute = nameof(CanRun))]
    private async Task RunCheckAsync()
    {
        if (!_activity.TryBegin()) return;
        var progress = StepProgress();
        try
        {
            var result = await Task.Run(
                () => _maintenanceService.CheckIntegrityAsync(CancellationToken.None, progress));

            AppendLine(MaintenanceText.Describe(result.Status));
            AppendTableList(Resources.Maintenance_TablesChecked, result.TablesChecked);
            AppendInterruption(Resources.Maintenance_CheckStoppedAtTable, result.Interruption);

            if (result.Status == MaintenanceCheckStatus.IntegrityFailed)
            {
                foreach (var message in result.IntegrityMessages)
                    AppendLine("  • " + message);
                AppendLine(Resources.Maintenance_AdviseRestore);
            }
            else if (result.Status == MaintenanceCheckStatus.ForeignKeyViolations)
            {
                foreach (var violation in result.ForeignKeyViolations)
                    AppendLine("  • " + violation);
            }
        }
        catch (Exception ex)
        {
            Log.Error(ex, "MaintenanceViewModel: RunCheckAsync failed");
            AppendLine(Resources.Maintenance_CheckFailed);
        }
        finally
        {
            _activity.End();
        }
    }

    [RelayCommand(CanExecute = nameof(CanRun))]
    private async Task OptimizeAndRepairAsync()
    {
        if (!_activity.TryBegin()) return;
        var progress = StepProgress();
        var backupReport = BackupProgress();
        try
        {
            var result = await Task.Run(
                () => _maintenanceService.OptimizeAndRepairAsync(CancellationToken.None, progress, backupReport));

            if (result.Success)
            {
                AppendLine(Resources.Maintenance_RepairDone);
                AppendTableList(Resources.Maintenance_TablesOptimized, result.TablesOptimized);
            }
            else if (result.Interruption is not null)
            {
                AppendLine(Resources.Maintenance_RepairInterrupted);
                if (!string.IsNullOrEmpty(result.ErrorMessage))
                    AppendLine("  " + result.ErrorMessage);
                AppendInterruption(Resources.Maintenance_RepairStoppedAtTable, result.Interruption);
            }
            else
            {
                AppendLine(Resources.Maintenance_RepairFailed);
                if (!string.IsNullOrEmpty(result.ErrorMessage))
                    AppendLine("  " + result.ErrorMessage);
            }
        }
        catch (Exception ex)
        {
            Log.Error(ex, "MaintenanceViewModel: OptimizeAndRepairAsync failed");
            AppendLine(Resources.Maintenance_RepairFailed);
        }
        finally
        {
            _activity.End();
        }
    }

    [RelayCommand(CanExecute = nameof(CanRun))]
    private async Task NormalizeTextAsync()
    {
        if (!_activity.TryBegin()) return;
        var progress = StepProgress();
        var backupReport = BackupProgress();
        try
        {
            if (!await _windowService.CloseBookEditorsAsync())
                return;

            var result = await Task.Run(
                () => _maintenanceService.NormalizeTextAsync(CancellationToken.None, progress, backupReport));

            if (!result.Success)
            {
                AppendLine(Resources.Maintenance_NormalizeFailed);
                if (!string.IsNullOrEmpty(result.ErrorMessage))
                    AppendLine("  " + result.ErrorMessage);
                return;
            }

            AppendLine(result.ChangedAnything ? Resources.Maintenance_NormalizeDone : Resources.Maintenance_NormalizeNothing);
            if (result.Columns.Count > 0)
            {
                AppendLine(Resources.Maintenance_NormalizedRows);
                foreach (var column in result.Columns)
                    AppendLine(string.Format(CultureInfo.CurrentCulture, "  {0}.{1}: {2}", column.Table, column.Column, column.Rows));
            }
            foreach (var collision in result.Merged)
                AppendLine("  • " + string.Format(Resources.Maintenance_NormalizeMerged, collision.Table, collision.Name));
            foreach (var collision in result.LeftAsIs)
                AppendLine("  • " + string.Format(Resources.Maintenance_NormalizeLeftAsIs, collision.Table, collision.Name));

            if (result.ChangedAnything)
            {
                // Titles and names now sort and match differently, and merged lookups are gone.
                _messenger.Send(new CollectionsChangedMessage());
                _messenger.Send(new LookupsChangedMessage());
                _messenger.Send(new BookSavedMessage(0));
            }
        }
        catch (Exception ex)
        {
            Log.Error(ex, "MaintenanceViewModel: NormalizeTextAsync failed");
            AppendLine(Resources.Maintenance_NormalizeFailed);
        }
        finally
        {
            _activity.End();
        }
    }

    [RelayCommand]
    private void Close() => CloseDialog?.Invoke();

    // Created on the UI thread, a Progress<T> posts each report to its synchronization context: the queue the
    // await continuation that appends the result goes through. A report made before the service returns is
    // therefore logged before the result. A second post from the callback would queue the line behind it.
    private IProgress<MaintenanceStep> StepProgress()
        => new Progress<MaintenanceStep>(step => AppendLine(MaintenanceText.Describe(step)));

    private IProgress<string> BackupProgress()
        => new Progress<string>(path => AppendLine(string.Format(Resources.Maintenance_SafetyBackupSaved, path)));

    // Reports how many tables an operation covered (localized "<label>: N") and lists their names on the next
    // indented line. No-op when the engine's operation isn't table-enumerable (empty list).
    private void AppendTableList(string countFormat, System.Collections.Generic.IReadOnlyList<string> tables)
    {
        if (tables.Count == 0)
            return;
        AppendLine(string.Format(countFormat, tables.Count));
        AppendLine("  " + string.Join(", ", tables));
    }

    private void AppendInterruption(string stoppedAtFormat, MaintenanceInterruption? interruption)
    {
        if (interruption is null)
            return;
        AppendLine("  " + string.Format(stoppedAtFormat, interruption.Table));
        if (interruption.TablesNotReached.Count > 0)
            AppendLine("  " + string.Format(Resources.Maintenance_TablesNotReached, string.Join(", ", interruption.TablesNotReached)));
    }

    private void AppendLine(string line) => LogText += line + Environment.NewLine;
}
