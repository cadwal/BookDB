using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using BookDB.Desktop.Books;
using BookDB.Desktop.Shell;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.DependencyInjection;
using Serilog;

namespace BookDB.Desktop.Windows;

/// <summary>
/// Concrete implementation of IWindowService. Shows modal dialogs and non-blocking windows.
/// </summary>
public sealed partial class WindowService : IWindowService
{
    private readonly IServiceProvider _serviceProvider;

    // Lazy MainWindow reference — resolved on first use after the visual tree is attached
    private MainWindow? _mainWindow;

    public WindowService(IServiceProvider serviceProvider)
    {
        _serviceProvider = serviceProvider;
    }

    private MainWindow GetMainWindow()
    {
        _mainWindow ??= _serviceProvider.GetRequiredService<MainWindow>();
        return _mainWindow;
    }

    private static Window? LiveMainWindow() =>
        Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime lt
            ? lt.MainWindow
            : null;

    /// <summary>
    /// Single show path for every <see cref="MessageDialogSpec"/>-shaped dialog, the ownerless
    /// startup path (no main window alive yet — shown non-modally) included. Any close without a
    /// button click answers with the spec's safe-close result. The answer is returned only once the
    /// dialog is gone: closing brings its owner to the front, over anything the caller opened before.
    /// </summary>
    private async Task<object?> ShowMessageDialogAsync(MessageDialogSpec spec, Window? owner = null)
    {
        var viewModel = new MessageDialogViewModel(spec);
        var dialog = new MessageDialog { DataContext = viewModel };
        var answer = spec.SafeCloseResult;
        viewModel.CloseDialog = result => { answer = result; dialog.Close(); };

        owner ??= LiveMainWindow();
        if (owner != null)
        {
            await dialog.ShowDialog(owner);
        }
        else
        {
            var closed = new TaskCompletionSource();
            dialog.Closed += (_, _) => closed.TrySetResult();
            dialog.Show();
            await closed.Task;
        }
        return answer;
    }

    // Every non-modal secondary window lives here — reuse/dedup, the Window menu, and shutdown all
    // derive from this one list rather than per-type fields.
    private readonly List<Window> _secondaryWindows = [];

    // Registers a menu-listed secondary window: tracks it for reuse/shutdown, adds its Window-menu
    // entry (kept in sync with the window Title), and tears both down when the window closes.
    private void RegisterOpenWindow(Window window, WindowCategory category)
    {
        _secondaryWindows.Add(window);
        var mainWindowViewModel = _serviceProvider.GetRequiredService<MainWindowViewModel>();
        var entry = new OpenWindowEntry(window.Title ?? string.Empty, new RelayCommand(window.Activate), category);
        mainWindowViewModel.AddOpenWindow(entry);
        window.PropertyChanged += (_, e) =>
        {
            if (e.Property == Window.TitleProperty)
                entry.Title = window.Title ?? string.Empty;
        };
        window.Closed += (_, _) =>
        {
            _secondaryWindows.Remove(window);
            mainWindowViewModel.RemoveOpenWindow(entry);
        };
    }

    public void CloseAllSecondaryWindows()
    {
        foreach (var window in _secondaryWindows.ToList())
        {
            if (window.IsVisible)
                window.Close();
        }
        _secondaryWindows.Clear();
    }

    /// <summary>
    /// Runs each open guarded window's close confirmation (unsaved Full-Details edits, …)
    /// before an app shutdown, activating the window so the user sees what the prompt is
    /// about. Any refusal aborts. Confirmed guards resolve their dirty state (save/discard),
    /// so the subsequent CloseAllSecondaryWindows closes them without re-prompting.
    /// </summary>
    public Task<bool> ConfirmCloseGuardedWindowsAsync() => ConfirmCloseAsync(_secondaryWindows.ToList());

    private static async Task<bool> ConfirmCloseAsync(IEnumerable<Window> windows)
    {
        foreach (var window in windows)
        {
            if (!window.IsVisible || window.DataContext is not ICloseGuard guard || !guard.ShouldGuardClose)
                continue;
            window.Activate();
            if (!await guard.ConfirmCloseAsync())
                return false;
        }
        return true;
    }

    public Task<bool> ConfirmOpenWorkAsync() =>
        _serviceProvider.GetRequiredService<MainWindowViewModel>().ConfirmOpenWorkAsync();

    public async Task<bool> CloseBookEditorsAsync()
    {
        var detailPanel = _serviceProvider.GetRequiredService<MainWindowViewModel>().BookDetail;
        var fullDetails = _secondaryWindows.OfType<FullDetailsWindow>().ToList();
        if (!await detailPanel.TryNavigateAwayAsync() || !await ConfirmCloseAsync(fullDetails))
            return false;

        if (detailPanel.IsEditMode)
            await detailPanel.DiscardEditAsync();
        foreach (var window in fullDetails)
            window.Close();
        return true;
    }

    public void CloseGuardedWindows()
    {
        foreach (var window in _secondaryWindows.Where(window => window is { IsVisible: true, DataContext: ICloseGuard }).ToList())
            window.Close();
    }

    public Task ShowEditorMessageAsync(object editor, string message) => ShowInfoAsync(
        message, Localization.Resources.Error_ActionFailed_Title,
        _secondaryWindows.FirstOrDefault(window => window.IsVisible && ReferenceEquals(window.DataContext, editor)) ?? GetMainWindow());

    public Task ShowInfoAsync(string body, string? title = null) => ShowInfoAsync(body, title, GetMainWindow());

    private Task ShowInfoAsync(string body, string? title, Window owner)
    {
        var spec = new MessageDialogSpec(
            title ?? Localization.Resources.AppDialog_Info_Title,
            body,
            [
                new DialogButton(Localization.Resources.Common_OK, null,
                    DialogButtonRole.Primary, IsDefault: true, IsCancel: true),
            ],
            SafeCloseResult: null);
        return ShowMessageDialogAsync(spec, owner);
    }

    public async Task<bool?> ShowConfirmAsync(string title, string body, Window? owner = null)
    {
        // Owner deliberately unforced: restart confirmations can fire during startup outage recovery,
        // before the main window exists — resolving it from DI here would construct it prematurely.
        var spec = new MessageDialogSpec(
            title,
            body,
            [
                new DialogButton(Localization.Resources.AppDialog_Yes_Button, true,
                    DialogButtonRole.Primary, IsDefault: true),
                new DialogButton(Localization.Resources.AppDialog_No_Button, false, IsCancel: true),
            ],
            SafeCloseResult: null,
            MinWidth: 360);
        return (bool?)await ShowMessageDialogAsync(spec, owner);
    }

    // The long operations run under Task.Run, so reports and Close arrive from worker threads —
    // every touch of the window/VM marshals to the UI thread.
    private sealed class ProgressWindowHandle(ProgressWindow window, ProgressWindowViewModel viewModel)
        : IProgressWindowHandle
    {
        public void Report(string value) => Dispatcher.UIThread.Post(() => viewModel.Status = value);

        // Close synchronously when already on the UI thread so a follow-up dialog (e.g. "backup saved")
        // never opens while this window's close is still queued behind it.
        public void Close()
        {
            if (Dispatcher.UIThread.CheckAccess())
                window.Close();
            else
                Dispatcher.UIThread.Post(window.Close);
        }
    }

    public IProgressWindowHandle ShowProgressWindow(string header)
    {
        var viewModel = new ProgressWindowViewModel(header);
        var window = new ProgressWindow { DataContext = viewModel };
        // Modal (ShowDialog, not awaited) so it blocks the main window while the operation runs and can
        // never fall behind it; the caller closes the handle when the work finishes.
        _ = window.ShowDialog(GetMainWindow());
        return new ProgressWindowHandle(window, viewModel);
    }

    public IProgressWindowHandle ShowBackupProgressWindow()
    {
        var viewModel = new ProgressWindowViewModel(Localization.Resources.Shutdown_BackupInProgress, isCard: true);
        var window = new ProgressWindow
        {
            DataContext = viewModel,
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
        };
        try
        {
            window.Show();
        }
        catch (Exception ex)
        {
            // Best-effort: a failed status window must never abort the backup itself.
            Log.Warning("Could not show backup status window — continuing without it: {Error}", ex.Message);
        }
        return new ProgressWindowHandle(window, viewModel);
    }
}
