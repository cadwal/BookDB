using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using BookDB.Data.Interfaces;
using BookDB.Models.Progress;
using Xunit;

namespace BookDB.Data.Tests;

/// <summary>
/// Startup runs the schema migrations and shows their progress on the splash screen. Each step must reach the
/// splash reporter as it is reported, on the same thread, not queued behind the migration that follows it.
/// </summary>
public sealed class DatabaseStartupServiceTests
{
    private sealed class RecordingReporter : IStartupProgressReporter
    {
        public List<(StartupStage Stage, int Current, int Total)> Reports { get; } = [];

        public event Action<ProgressUpdate<StartupStage>>? ProgressChanged { add { } remove { } }

        public void Report(StartupStage stage, int current = 0, int total = 0) => Reports.Add((stage, current, total));
    }

    private sealed class ScriptedRunner(RecordingReporter reporter) : IDbUpRunner
    {
        public CancellationToken ReceivedToken { get; private set; }

        public Task RunAsync(IProgress<(int applied, int total)> progress, CancellationToken ct)
        {
            ReceivedToken = ct;
            for (var applied = 1; applied <= 3; applied++)
            {
                progress.Report((applied, 3));
                Assert.Equal((StartupStage.ApplyingMigrations, applied, 3), reporter.Reports[^1]);
            }
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task EachMigrationStepReachesTheSplashAsItIsReported()
    {
        var reporter = new RecordingReporter();
        var runner = new ScriptedRunner(reporter);
        using var cancellation = new CancellationTokenSource();
        var service = new DatabaseStartupService(runner, reporter);

        await service.StartAsync(cancellation.Token);

        Assert.Equal(3, reporter.Reports.Count);
        Assert.Equal(cancellation.Token, runner.ReceivedToken);
        await service.StopAsync(CancellationToken.None);
    }
}
