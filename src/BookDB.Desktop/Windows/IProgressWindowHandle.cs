namespace BookDB.Desktop.Windows;

/// <summary>
/// Live progress window: report status lines through <see cref="System.IProgress{T}.Report"/> (safe from
/// any thread) and call <see cref="Close"/> when the work finishes. Callers never hold the window itself.
/// </summary>
public interface IProgressWindowHandle : System.IProgress<string>
{
    void Close();
}
