using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using BookDB.Data.Interfaces;
using BookDB.Desktop.Library;
using BookDB.Desktop.Settings;
using BookDB.Desktop.Shell;
using BookDB.Desktop.Statistics;
using BookDB.Logic.Library;
using Microsoft.Extensions.DependencyInjection;

namespace BookDB.Desktop.Windows;

public sealed partial class WindowService
{
    public async Task<BackupConflictChoice> ShowBackupConflictAsync(string existingPath)
    {
        // The suffixed name shown on the default button is the first free "name-N" slot, matching
        // what the backup writes when the user lets it keep both files.
        var dir = System.IO.Path.GetDirectoryName(existingPath)!;
        var nameNoExt = System.IO.Path.GetFileNameWithoutExtension(existingPath);
        var ext = System.IO.Path.GetExtension(existingPath);
        var suffixName = $"{nameNoExt}-1{ext}";
        for (var i = 1; i < 1000; i++)
        {
            var candidate = System.IO.Path.Combine(dir, $"{nameNoExt}-{i}{ext}");
            if (!System.IO.File.Exists(candidate)) { suffixName = $"{nameNoExt}-{i}{ext}"; break; }
        }

        var spec = new MessageDialogSpec(
            Localization.Resources.AppDialog_BackupConflict_Title,
            string.Format(Localization.Resources.AppDialog_BackupConflict_Body, System.IO.Path.GetFileName(existingPath)),
            [
                new DialogButton(string.Format(Localization.Resources.AppDialog_BackupConflict_SaveAs, suffixName),
                    BackupConflictChoice.AddSuffix, DialogButtonRole.Primary, IsDefault: true),
                new DialogButton(Localization.Resources.AppDialog_BackupConflict_Overwrite, BackupConflictChoice.Overwrite),
                new DialogButton(Localization.Resources.Common_Cancel, BackupConflictChoice.Cancel, IsCancel: true),
            ],
            SafeCloseResult: BackupConflictChoice.Cancel,
            MinWidth: 360);
        return (BackupConflictChoice)(await ShowMessageDialogAsync(spec, GetMainWindow()))!;
    }

    public async Task ShowSettingsAsync(Window? owner = null, SettingsSection? section = null)
    {
        var viewModel = _serviceProvider.GetRequiredService<SettingsWindowViewModel>();
        if (section == SettingsSection.Database)
            viewModel.ShowDatabaseTab();
        var window = new SettingsWindow { DataContext = viewModel };
        viewModel.CloseDialog = _ => window.Close();
        _secondaryWindows.Add(window);
        window.Closed += (_, _) => _secondaryWindows.Remove(window);
        // Load tab content after the window is shown: the per-database tabs query the database, so an unreachable
        // server (the case where Settings is opened to switch backend) must not delay the window from appearing.
        _ = viewModel.InitializeAsync();
        await window.ShowDialog<object?>(owner ?? GetMainWindow());
    }

    public async Task ShowMaintenanceDialogAsync()
    {
        var viewModel = _serviceProvider.GetRequiredService<MaintenanceViewModel>();
        var window = new MaintenanceDialog { DataContext = viewModel };
        viewModel.CloseDialog = () => window.Close();
        _secondaryWindows.Add(window);
        window.Closed += (_, _) => _secondaryWindows.Remove(window);
        await window.ShowDialog<object?>(GetMainWindow());
    }

    public async Task OpenStatisticsWindowAsync()
    {
        var existing = _secondaryWindows.OfType<StatisticsWindow>().FirstOrDefault();
        if (existing is { IsVisible: true })
        {
            existing.Activate();
            return;
        }

        var viewModel = _serviceProvider.GetRequiredService<StatisticsWindowViewModel>();
        // Load before showing so a failed load (e.g. the remote DB is down) never opens a blank statistics
        // window — TryRefreshAsync surfaces a connection loss on the status indicator instead.
        if (!await viewModel.TryRefreshAsync())
            return;
        var window = new StatisticsWindow { DataContext = viewModel };
        viewModel.CloseWindow = () => window.Close();
        RegisterOpenWindow(window, WindowCategory.Utility);
        window.Show(GetMainWindow());
    }

    public async Task<BookDB.Logic.Output.PrintParameters?> ShowPrintDialogAsync(
        IReadOnlySet<int>? collectionIds,
        IReadOnlyList<int>? searchBookIds,
        Dictionary<string, HashSet<int>>? facetFilters,
        string? sortColumn,
        bool sortAscending,
        int bookCount = 0)
    {
        var viewModel = _serviceProvider.GetRequiredService<PrintDialogViewModel>();
        await viewModel.InitializeAsync(collectionIds, searchBookIds, facetFilters, sortColumn, sortAscending, bookCount);
        var dialog = new PrintDialog { DataContext = viewModel };
        viewModel.CloseDialog = result => dialog.Close(result);
        return await dialog.ShowDialog<BookDB.Logic.Output.PrintParameters?>(GetMainWindow());
    }

    public async Task<(string Format, string Folder)?> ShowBackupFormatDialogAsync(
        bool supportsFileBackup, string configDefault, string defaultFolder)
    {
        var filePicker = _serviceProvider.GetRequiredService<BookDB.Models.Interfaces.IFilePickerService>();
        var viewModel = new BackupFormatDialogViewModel(supportsFileBackup, configDefault, defaultFolder, filePicker);
        var dialog = new BackupFormatDialog { DataContext = viewModel };
        viewModel.CloseDialog = _ => dialog.Close();
        await dialog.ShowDialog(GetMainWindow());
        return viewModel.Result is null ? null : (viewModel.Result, viewModel.DestinationFolder);
    }

    public async Task<bool> ShowConnectDialogAsync(Window owner)
    {
        var heartbeat = _serviceProvider.GetRequiredService<IHeartbeatService>();
        if (!heartbeat.IsEnabled)
            return true;

        var sessions = await heartbeat.GetActiveSessionsAsync();
        if (sessions.Count == 0)
            return true;

        var viewModel = new ConnectDialogViewModel(sessions, _serviceProvider.GetRequiredService<TimeProvider>());
        var dialog = new ConnectDialog { DataContext = viewModel };
        viewModel.CloseDialog = () => dialog.Close();
        viewModel.StartCountdown();
        await dialog.ShowDialog(owner);
        return viewModel.Result == ConnectChoice.ConnectAnyway;
    }

    public async Task<StartupFailureOutcome> ShowStartupFailureDialogAsync(
        ConnectionProbeResult initialResult,
        Func<System.Threading.CancellationToken, Task<ConnectionProbeResult>> connect,
        Window owner)
    {
        var viewModel = new StartupFailureViewModel(initialResult, connect);
        var dialog = new StartupFailureDialog { DataContext = viewModel };
        viewModel.CloseDialog = () => dialog.Close();
        await dialog.ShowDialog(owner);
        // Closing the window with no explicit choice is treated as Quit — never proceed on a bad connection.
        return viewModel.Outcome ?? StartupFailureOutcome.Quit;
    }

    public async Task<WriteFailureChoice> ShowWriteFailureDialogAsync(string message)
    {
        // Retry carries Enter, Esc and the window X: dismissing this dialog by any
        // reflex path re-attempts the write — only an explicit Discard drops work.
        var spec = new MessageDialogSpec(
            Localization.Resources.WriteFailure_Title,
            message,
            [
                new DialogButton(Localization.Resources.WriteFailure_Retry_Button, WriteFailureChoice.Retry,
                    DialogButtonRole.Primary, IsDefault: true, IsCancel: true),
                new DialogButton(Localization.Resources.WriteFailure_Discard_Button, WriteFailureChoice.Discard),
            ],
            SafeCloseResult: WriteFailureChoice.Retry,
            MinWidth: 380);
        // Owned by the main window, it could open behind the Full Details window whose save failed.
        Avalonia.Controls.Window owner = _secondaryWindows.LastOrDefault(window => window.IsActive) ?? GetMainWindow();
        return (WriteFailureChoice)(await ShowMessageDialogAsync(spec, owner))!;
    }

    public async Task<bool> ShowConnectionLostEscalationDialogAsync()
    {
        // Keep-waiting is the safe answer on Enter, Esc and X; Quit (destructive) takes a pointed click.
        var spec = new MessageDialogSpec(
            Localization.Resources.ConnectionLost_Title,
            Localization.Resources.ConnectionLost_Body,
            [
                new DialogButton(Localization.Resources.ConnectionLost_KeepWaiting_Button, false,
                    DialogButtonRole.Primary, IsDefault: true, IsCancel: true),
                new DialogButton(Localization.Resources.ConnectionLost_Quit_Button, true),
            ],
            SafeCloseResult: false,
            MinWidth: 380);
        return (bool)(await ShowMessageDialogAsync(spec, GetMainWindow()))!;
    }

    public async Task<RestoreTargetChoice> ShowRestoreTargetAsync(string archivedServerDescription)
    {
        var viewModel = new RestoreTargetViewModel(archivedServerDescription);
        var dialog = new RestoreTargetDialog { DataContext = viewModel };
        var choice = new TaskCompletionSource<RestoreTargetChoice>();
        viewModel.CloseDialog = result => { choice.TrySetResult(result); dialog.Close(); };
        dialog.Closed += (_, _) => choice.TrySetResult(RestoreTargetChoice.Cancel);
        await dialog.ShowDialog(GetMainWindow());
        return await choice.Task;
    }
}
