using System;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace BookDB.Desktop.UITests.Harness;

/// <summary>
/// Holds the UI thread while a scripted service runs off it, so that what the service posts to the UI thread and the
/// continuation of its result are all queued before the UI thread runs any of them. An idle UI thread would race to
/// run the service's first post before the result arrives, and hide a report queued behind the result. The scripted
/// service calls <see cref="Returning"/> as its last act.
/// </summary>
public sealed class HeldServiceCall : IDisposable
{
    // After Returning, the service's thread still completes its task and posts the continuation. Judged: too short a
    // margin only lets a test miss a disorder, never fails a correct order.
    private const int ContinuationMarginMilliseconds = 100;

    private static readonly TimeSpan ServiceTimeout = TimeSpan.FromSeconds(10);

    private readonly ManualResetEventSlim _returning = new();

    public void Returning() => _returning.Set();

    /// <summary>Starts the command on the UI thread, holds the thread until the service returns, then awaits it.</summary>
    public async Task RunAsync(Func<Task> start, CancellationToken cancellationToken)
    {
        var running = start();
        Assert.True(_returning.Wait(ServiceTimeout, cancellationToken),
            "the scripted service was not called: the command awaits something on the UI thread before it");
        Thread.Sleep(ContinuationMarginMilliseconds);
        await running;
    }

    public void Dispose() => _returning.Dispose();
}
