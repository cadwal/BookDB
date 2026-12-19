using CommunityToolkit.Mvvm.ComponentModel;

namespace BookDB.Desktop.Library;

/// <summary>
/// What the Maintenance dialog's tabs share: one action at a time runs on the library, from the question it asks to its
/// result, whichever tab started it.
/// </summary>
public sealed class MaintenanceActivity : ObservableObject
{
    private bool _isRunning;

    public bool IsRunning
    {
        get => _isRunning;
        private set => SetProperty(ref _isRunning, value);
    }

    /// <summary>False when an action is running already. The caller that gets true calls <see cref="End"/>.</summary>
    public bool TryBegin()
    {
        if (IsRunning)
            return false;
        IsRunning = true;
        return true;
    }

    public void End() => IsRunning = false;
}
