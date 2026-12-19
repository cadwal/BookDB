using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Serilog;

namespace BookDB.Desktop.Startup;

/// <summary>
/// Runs the stop steps of a shutdown in order, each within a budget of its own.
/// <para>
/// One budget shared by every step let a slow first step spend the time of the ones behind it, so they were
/// cancelled before they began. Here a step that overruns, or ignores its token, or throws, is logged and
/// left behind, and the next step still gets its full budget.
/// </para>
/// </summary>
internal static class ShutdownSteps
{
    internal static async Task RunAsync(
        IEnumerable<(string Name, Func<CancellationToken, Task> Stop)> steps, TimeSpan budgetPerStep)
    {
        foreach (var (name, stop) in steps)
        {
            using var budget = new CancellationTokenSource(budgetPerStep);
            try
            {
                await stop(budget.Token).WaitAsync(budget.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (budget.IsCancellationRequested)
            {
                Log.Warning("Shutdown: {Step} did not stop within {Budget} — continuing", name, budgetPerStep);
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Shutdown: stopping {Step} failed — continuing", name);
            }
        }
    }
}
