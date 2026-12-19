using System.Threading;
using BookDB.Mobile.Diagnostics;
using BookDB.Mobile.Localization;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BookDB.Mobile.ViewModels;

/// <summary>The phone's log switch, the same on the pairing page and in Settings, and the line under it for what
/// went wrong.</summary>
public sealed partial class DiagnosticsSwitchViewModel(CompanionDiagnostics diagnostics) : ObservableObject
{
    /// <summary>The box shows what the user chose, which could not be saved, until it is put back.</summary>
    private bool _showsUnsaved;

    [ObservableProperty]
    private string? _message;

    public bool IsEnabled
    {
        get => diagnostics.Enabled != _showsUnsaved;
        set
        {
            if (value == IsEnabled)
                return;

            diagnostics.Enabled = value;
            _showsUnsaved = diagnostics.Enabled != value;
            Message = _showsUnsaved ? Resources.Settings_DiagnosticsNotSaved : null;
            OnPropertyChanged();

            if (!_showsUnsaved)
                return;

            // Once this write is over: the box ignores a change raised while it is writing.
            if (SynchronizationContext.Current is { } context)
                context.Post(_ => PutBack(), null);
            else
                PutBack();
        }
    }

    private void PutBack()
    {
        _showsUnsaved = false;
        OnPropertyChanged(nameof(IsEnabled));
    }
}
