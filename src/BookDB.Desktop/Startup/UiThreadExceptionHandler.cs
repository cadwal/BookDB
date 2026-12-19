using System;

namespace BookDB.Desktop.Startup;

/// <summary>
/// Decides what an exception that reaches the UI thread's dispatcher means. Once the main window is up, a lost
/// connection goes to the status indicator and anything else fails the action only. Before that, there is no
/// indicator to show and no action to retry, and a process left running would hold the instance lock behind the
/// splash, so every fault ends it.
/// </summary>
internal sealed class UiThreadExceptionHandler(
    Func<bool> isMainWindowUp,
    Func<Exception, bool> tryReportConnectionLoss,
    Action<Exception> reportFault,
    Action<Exception> reportStartupFailure,
    Action exit)
{
    private bool _startupFailed;

    public void Handle(Exception exception)
    {
        if (!isMainWindowUp())
            FailStartup(exception);
        else if (!tryReportConnectionLoss(exception))
            reportFault(exception);
    }

    /// <summary>Reports the first failure only: its report closes the log, and a later one would replace its note.</summary>
    public void FailStartup(Exception exception)
    {
        if (_startupFailed)
            return;
        _startupFailed = true;
        reportStartupFailure(exception);
        exit();
    }
}
