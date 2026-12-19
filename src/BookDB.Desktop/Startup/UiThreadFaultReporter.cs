using System;
using System.Threading.Tasks;
using BookDB.Desktop.Localization;
using Serilog;

namespace BookDB.Desktop.Startup;

/// <summary>
/// An exception that reaches the UI thread's dispatcher once the main window is up: the action it interrupted
/// failed, but the library's own writes are transactional, so the app keeps running rather than throwing away
/// unsaved edits elsewhere. The logger stays open so the next event still reaches the file.
/// </summary>
internal sealed class UiThreadFaultReporter(AppDataLocation location, Func<string, string, Task> showMessage)
{
    // A fault in a render or timer path throws again on every pass; each throw is logged, but one message at a
    // time is shown, or the user could never get past them.
    private bool _messageShowing;

    public void Report(Exception exception)
    {
        Log.Error(exception, "Unhandled exception on the UI thread; the action failed and BookDB keeps running");

        if (_messageShowing)
            return;
        _messageShowing = true;
        _ = ShowMessageAsync(string.Format(Resources.Error_UnexpectedFault_Message, location.LogPathFor(DateTime.Now)));
    }

    private async Task ShowMessageAsync(string message)
    {
        try
        {
            await showMessage(message, Resources.Error_ActionFailed_Title);
        }
        catch (Exception exception)
        {
            Log.Error(exception, "Showing the message for a UI-thread fault failed");
        }
        finally
        {
            _messageShowing = false;
        }
    }
}
