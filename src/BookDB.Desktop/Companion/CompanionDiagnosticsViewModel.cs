using System;
using System.Globalization;
using BookDB.Desktop.Localization;
using BookDB.Desktop.Shell;
using BookDB.Desktop.Startup;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Serilog;

namespace BookDB.Desktop.Companion;

/// <summary>Maintenance's Diagnostics tab: the companion log's switch, and the way to the folder it is in.</summary>
public sealed partial class CompanionDiagnosticsViewModel : ObservableObject
{
    private readonly CompanionHostManager _manager;
    private readonly AppDataLocation _location;
    private readonly Action<string> _open;

    [ObservableProperty]
    private bool _isEnabled;

    [ObservableProperty]
    private string? _errorMessage;

    public CompanionDiagnosticsViewModel(
        CompanionHostManager manager, AppDataLocation location, Action<string>? open = null)
    {
        _open = open ?? SystemLauncher.Open;
        _manager = manager;
        _location = location;
        _isEnabled = manager.Current.DiagnosticsEnabled;
    }

    partial void OnIsEnabledChanged(bool value) => _manager.SetDiagnosticsEnabled(value);

    [RelayCommand]
    private void OpenLogFolder()
    {
        ErrorMessage = null;
        try
        {
            _open(_location.LogsFolderPath);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "CompanionDiagnostics: failed to open the log folder {Folder}", _location.LogsFolderPath);
            ErrorMessage = string.Format(
                CultureInfo.CurrentCulture, Resources.Diagnostics_OpenLogFolderFailed, _location.LogsFolderPath);
        }
    }
}
