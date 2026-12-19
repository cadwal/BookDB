using System.Threading.Tasks;
using BookDB.Desktop.Localization;
using BookDB.Models.Interfaces;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Serilog;

namespace BookDB.Desktop.Settings;

public sealed partial class SettingsApplicationAccessTabViewModel : ObservableObject
{
    private readonly IShortcutService _shortcutService;

    public SettingsApplicationAccessTabViewModel(IShortcutService shortcutService, bool isStoreInstall = false)
    {
        _shortcutService = shortcutService;
        IsStoreInstall = isStoreInstall;
        RefreshStates();
    }

    /// <summary>The Store package declares its own Start-menu entry and desktop shortcut, so the buttons that
    /// make them by hand are not offered: theirs would point into a folder the next Store update replaces.</summary>
    public bool IsStoreInstall { get; }

    public bool IsWindows => _shortcutService.IsWindows && !IsStoreInstall;
    public bool IsLinux => _shortcutService.IsLinux;
    public bool IsUnsupported => !_shortcutService.IsSupported;

    [ObservableProperty]
    private string _startMenuState = string.Empty;

    [ObservableProperty]
    private string _desktopState = string.Empty;

    [ObservableProperty]
    private string _applicationMenuState = string.Empty;

    [ObservableProperty]
    private string? _statusMessage;

    // Action tab — nothing to persist; refresh the live shortcut states when the tab loads.
    public Task LoadAsync()
    {
        RefreshStates();
        return Task.CompletedTask;
    }

    public Task SaveAsync() => Task.CompletedTask;

    [RelayCommand]
    private void AddToStartMenu() => Report(_shortcutService.CreateStartMenuShortcut());

    [RelayCommand]
    private void AddDesktopShortcut() => Report(_shortcutService.CreateDesktopShortcut());

    [RelayCommand]
    private void AddToApplicationMenu() => Report(_shortcutService.CreateApplicationMenuEntry());

    private void Report(ShortcutResult result)
    {
        if (result.Status == ShortcutStatus.Failed)
            Log.Error("SettingsApplicationAccessTabViewModel: shortcut creation failed: {Error}", result.Error);

        StatusMessage = result.Status switch
        {
            ShortcutStatus.Created => Resources.Settings_AppAccess_StatusCreated,
            ShortcutStatus.CreatedWithWingetWarning => Resources.Settings_AppAccess_StatusWingetWarning,
            _ => Resources.Settings_AppAccess_StatusFailed,
        };
        RefreshStates();
    }

    private void RefreshStates()
    {
        if (IsWindows)
        {
            StartMenuState = Describe(_shortcutService.GetStartMenuShortcutState());
            DesktopState = Describe(_shortcutService.GetDesktopShortcutState());
        }
        else if (_shortcutService.IsLinux)
        {
            ApplicationMenuState = Describe(_shortcutService.GetApplicationMenuEntryState());
        }
    }

    private static string Describe(ShortcutState state) => state switch
    {
        ShortcutState.UpToDate => Resources.Settings_AppAccess_State_UpToDate,
        ShortcutState.Mismatch => Resources.Settings_AppAccess_State_Mismatch,
        ShortcutState.Missing => Resources.Settings_AppAccess_State_Missing,
        _ => string.Empty,
    };
}
