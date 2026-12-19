using System;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using BookDB.Data.Interfaces;
using BookDB.Desktop.Shell;
using BookDB.Desktop.Windows;
using Serilog;

namespace BookDB.Desktop.Startup;

internal enum StartupConnectionOutcome { Connected, Quit, Restarting }

/// <summary>
/// Reaches the configured server before the host runs its migrations against it. While it cannot be reached, the
/// user is offered a retry, Settings or Quit, until one of them settles it.
/// </summary>
internal static class StartupConnection
{
    public static async Task<StartupConnectionOutcome> EstablishAsync(
        IWindowService windowService,
        IApplicationRestartService restartService,
        Func<CancellationToken, Task<ConnectionProbeResult>> probeConnection,
        Window owner)
    {
        var probe = await probeConnection(CancellationToken.None);
        while (!probe.IsSuccess)
        {
            var outcome = await windowService.ShowStartupFailureDialogAsync(probe, probeConnection, owner);
            if (outcome == StartupFailureOutcome.Proceed)
                return StartupConnectionOutcome.Connected;
            if (outcome == StartupFailureOutcome.Quit)
                return StartupConnectionOutcome.Quit;

            // An exception that escaped the async-void startup path would end the process. Log and loop back to the
            // failure dialog instead, so recovery always stays reachable.
            try
            {
                await windowService.ShowSettingsAsync(owner);
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Opening settings from the startup-failure recovery flow failed");
            }

            // The restart closes Settings while it is still shutting down; a Quit offered now would lose it.
            if (restartService.IsRestarting)
                return StartupConnectionOutcome.Restarting;
            probe = await probeConnection(CancellationToken.None);
        }
        return StartupConnectionOutcome.Connected;
    }
}
