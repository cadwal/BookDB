using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using BookDB.Desktop.Cataloguing;
using BookDB.Desktop.UpdateCheck;
using BookDB.Desktop.Shell;
using BookDB.Help;
using Microsoft.Extensions.DependencyInjection;

namespace BookDB.Desktop.Windows;

public sealed partial class WindowService
{
    public async Task ShowUpdateHintAsync(InstallChannel channel, string latestVersion, string currentVersion)
    {
        const string releaseUrl = "https://github.com/cadwal/BookDB/releases/latest";

        var (spec, command) = UpdateHint(channel, latestVersion, currentVersion);
        var result = await ShowMessageDialogAsync(spec, GetMainWindow());

        if (result as string == CopyCommandResult && command is not null)
            await _serviceProvider.GetRequiredService<IClipboardService>().SetTextAsync(command);
        else if (result as string == OpenGitHubResult)
            SystemLauncher.Open(releaseUrl);
    }

    internal const string CopyCommandResult = "copy";
    internal const string OpenGitHubResult = "open";

    /// <summary>The dialog that says how this install is updated, and the command it can copy, if it is one.</summary>
    internal static (MessageDialogSpec Spec, string? Command) UpdateHint(
        InstallChannel channel, string latestVersion, string currentVersion)
    {
        var header = string.Format(Localization.Resources.Update_Dialog_Body, latestVersion, currentVersion);
        string body;
        string? command = null;
        var buttons = new List<DialogButton>();
        switch (channel)
        {
            case InstallChannel.Winget:
                command = "winget upgrade cadwal.BookDB";
                body = header + "\n\n" + string.Format(Localization.Resources.Update_Hint_Winget, command);
                buttons.Add(new DialogButton(Localization.Resources.Update_CopyCommand, CopyCommandResult, DialogButtonRole.Primary, IsDefault: true));
                break;
            case InstallChannel.AppMan:
                command = "am -u bookdb";
                body = header + "\n\n" + string.Format(Localization.Resources.Update_Hint_AppMan, command);
                buttons.Add(new DialogButton(Localization.Resources.Update_CopyCommand, CopyCommandResult, DialogButtonRole.Primary, IsDefault: true));
                break;
            case InstallChannel.Store:
                body = header + "\n\n" + Localization.Resources.Settings_General_StoreUpdates;
                break;
            case InstallChannel.GitHub:
                body = header + "\n\n" + Localization.Resources.Update_Hint_GitHub;
                buttons.Add(new DialogButton(Localization.Resources.Update_OpenGitHub, OpenGitHubResult, DialogButtonRole.Primary, IsDefault: true));
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(channel), channel, null);
        }
        buttons.Add(new DialogButton(Localization.Resources.Common_Close, null, IsCancel: true));

        var spec = new MessageDialogSpec(
            Localization.Resources.Update_Dialog_Title, body, buttons, SafeCloseResult: null, MinWidth: 440);
        return (spec, command);
    }

    public void OpenHelpWindow(HelpTab tab)
    {
        var existing = _secondaryWindows.OfType<HelpWindow>().FirstOrDefault();
        if (existing is { IsVisible: true })
        {
            existing.Activate();
            (existing.DataContext as HelpWindowViewModel)!.SelectedTabIndex = (int)tab;
            return;
        }
        var viewModel = _serviceProvider.GetRequiredService<HelpWindowViewModel>();
        var window = new HelpWindow { DataContext = viewModel };
        viewModel.CloseWindow = () => window.Close();
        RegisterOpenWindow(window, WindowCategory.Utility);
        window.Show(GetMainWindow());
        _ = viewModel.InitializeAsync(tab); // fire-and-forget; content loads after window is shown
    }

    // The confirming close is never the Enter default; Esc/X keep the app running.
    private static MessageDialogSpec BatchWarningSpec(string body, string confirmButtonText) => new(
        Localization.Resources.BatchQueue_ShutdownWarning_Title,
        body,
        [
            new DialogButton(confirmButtonText, true),
            new DialogButton(Localization.Resources.Shutdown_KeepRunning, false, IsCancel: true),
        ],
        SafeCloseResult: false,
        MinWidth: 360);

    public async Task<bool?> ShowBatchShutdownWarningAsync()
    {
        var spec = BatchWarningSpec(
            Localization.Resources.BatchQueue_ShutdownWarning_Body, Localization.Resources.Shutdown_CloseAndPause);
        Window owner = _secondaryWindows.OfType<BatchQueueWindow>().FirstOrDefault() as Window ?? GetMainWindow();
        return (bool?)await ShowMessageDialogAsync(spec, owner);
    }

    public async Task<bool?> ShowMainShutdownWarningAsync()
    {
        var spec = BatchWarningSpec(
            Localization.Resources.BatchQueue_ShutdownWarning_Body, Localization.Resources.Shutdown_CloseApplication);
        return (bool?)await ShowMessageDialogAsync(spec, GetMainWindow());
    }

    public async Task<bool?> ShowBatchStopWarningAsync()
    {
        var spec = BatchWarningSpec(
            Localization.Resources.BatchQueue_StopWarning_Body, Localization.Resources.BatchQueue_StopWarning_Stop);
        return (bool?)await ShowMessageDialogAsync(spec, GetMainWindow());
    }

    public async Task ShowAboutAsync()
    {
        var viewModel = new AboutWindowViewModel();
        var dialog = new AboutWindow { DataContext = viewModel };
        viewModel.CloseWindow = () => dialog.Close();
        await dialog.ShowDialog(GetMainWindow());
    }

    public async Task ShowReleaseNotesAsync(string version, string markdown)
    {
        var viewModel = new ReleaseNotesViewModel(version, markdown);
        var window = new ReleaseNotesWindow { DataContext = viewModel };
        viewModel.CloseWindow = () => window.Close();
        await window.ShowDialog(GetMainWindow());
    }

    public async Task<ReleaseNotesChoice> ShowReleaseNotesPromptAsync(string version)
    {
        var spec = new MessageDialogSpec(
            Localization.Resources.ReleaseNotes_Prompt_Title,
            string.Format(Localization.Resources.ReleaseNotes_Prompt_Body, version),
            [
                new DialogButton(Localization.Resources.AppDialog_Yes_Button, ReleaseNotesChoice.Show,
                    DialogButtonRole.Primary, IsDefault: true),
                new DialogButton(Localization.Resources.ReleaseNotes_Prompt_Skip_Button, ReleaseNotesChoice.Skip),
                new DialogButton(Localization.Resources.Common_Cancel, ReleaseNotesChoice.Defer, IsCancel: true),
            ],
            SafeCloseResult: ReleaseNotesChoice.Defer,
            MinWidth: 380);
        return (ReleaseNotesChoice)(await ShowMessageDialogAsync(spec, GetMainWindow()))!;
    }
}
