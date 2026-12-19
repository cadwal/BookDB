using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using BookDB.Desktop.Startup;
using Xunit;

namespace BookDB.Desktop.Tests.Startup;

public sealed class ShutdownStepsTests
{
    private static readonly TimeSpan Budget = TimeSpan.FromMilliseconds(200);

    [Fact]
    public async Task AStepThatNeverFinishes_LeavesTheNextItsWholeBudget()
    {
        var hung = new TaskCompletionSource();
        var nextStartedWithTimeLeft = false;

        await ShutdownSteps.RunAsync(
            [
                // Ignores its token, as a teardown with no token of its own does.
                ("hung", _ => hung.Task),
                ("next", token =>
                {
                    nextStartedWithTimeLeft = !token.IsCancellationRequested;
                    return Task.CompletedTask;
                }),
            ],
            Budget).WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        Assert.True(nextStartedWithTimeLeft);
    }

    [Fact]
    public async Task AStepThatOverrunsItsBudget_DoesNotCancelTheNext()
    {
        CancellationToken nextToken = default;

        await ShutdownSteps.RunAsync(
            [
                ("slow", token => Task.Delay(Timeout.Infinite, token)),
                ("next", token =>
                {
                    nextToken = token;
                    return Task.Delay(Budget / 4, token);
                }),
            ],
            Budget);

        Assert.False(nextToken.IsCancellationRequested);
    }

    [Fact]
    public async Task AStepThatThrows_DoesNotStopTheRest_AndTheyRunInOrder()
    {
        var ran = new List<string>();

        await ShutdownSteps.RunAsync(
            [
                ("first", _ => { ran.Add("first"); return Task.CompletedTask; }),
                ("broken", _ => { ran.Add("broken"); throw new InvalidOperationException("the socket is already gone"); }),
                ("asynchronously broken", async _ => { ran.Add("asynchronously broken"); await Task.Yield(); throw new InvalidOperationException("late"); }),
                ("last", _ => { ran.Add("last"); return Task.CompletedTask; }),
            ],
            Budget);

        Assert.Equal(["first", "broken", "asynchronously broken", "last"], ran);
    }
}
