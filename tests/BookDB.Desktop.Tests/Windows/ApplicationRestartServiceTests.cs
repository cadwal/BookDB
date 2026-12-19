using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using BookDB.Desktop.Startup;
using BookDB.Desktop.Windows;
using BookDB.Logic.Cataloguing;
using NSubstitute;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using Xunit;

namespace BookDB.Desktop.Tests.Windows;

/// <summary>
/// A restart hands over to a new copy of the app. That copy has to know it is the replacement (so it waits for
/// the instance lock rather than handing focus back), and it has to open the same data directory, read back
/// through the parser startup itself uses.
/// </summary>
public sealed class ApplicationRestartServiceTests
{
    private static readonly Func<string, string?> NoEnvironment = _ => null;

    [Fact]
    public void TheReplacementIsTheSameExecutable_MarkedAsARelaunch_InTheDefaultDirectory()
    {
        var startInfo = ApplicationRestartService.BuildRelaunch("bookdb-executable", AppDataLocation.UserDefault())!;

        Assert.Equal("bookdb-executable", startInfo.FileName);
        Assert.False(startInfo.UseShellExecute);
        Assert.Equal([SingleInstanceGate.RelaunchArgument], startInfo.ArgumentList);
        Assert.Null(DataDirectoryOption.Resolve([.. startInfo.ArgumentList], NoEnvironment));
    }

    [Fact]
    public void AChosenDataDirectory_IsCarriedToTheReplacement()
    {
        var directory = Path.Combine(Path.GetTempPath(), "BookDB data with spaces");

        var startInfo = ApplicationRestartService.BuildRelaunch(
            "bookdb-executable", new AppDataLocation(directory, IsOverride: true))!;

        Assert.Equal(SingleInstanceGate.RelaunchArgument, startInfo.ArgumentList.First());
        Assert.Equal(Path.GetFullPath(directory), DataDirectoryOption.Resolve([.. startInfo.ArgumentList], NoEnvironment));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void AnUnknownExecutable_StartsNoReplacement(string? executablePath)
    {
        Assert.Null(ApplicationRestartService.BuildRelaunch(executablePath, AppDataLocation.UserDefault()));
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(null, false)]
    public async Task OnlyAnExplicitYesConfirmsTheRestart(bool? answer, bool confirmed)
    {
        var windows = Substitute.For<IWindowService>();
        windows.ShowConfirmAsync(Arg.Any<string>(), "Restart to apply?", Arg.Any<Avalonia.Controls.Window?>())
            .Returns(Task.FromResult(answer));

        windows.ConfirmOpenWorkAsync().Returns(true);

        Assert.Equal(confirmed, await NewService(windows).ConfirmRestartAsync("Restart to apply?"));
        await windows.Received(confirmed ? 1 : 0).ConfirmOpenWorkAsync();
    }

    [Fact]
    public async Task OpenWorkTheUserKeeps_PutsTheRestartOff()
    {
        var windows = Substitute.For<IWindowService>();
        windows.ShowConfirmAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<Avalonia.Controls.Window?>()).Returns(true);
        windows.ConfirmOpenWorkAsync().Returns(false);

        Assert.False(await NewService(windows).ConfirmRestartAsync("Restart to apply?"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task BeforeALibraryChange_TheBatchIsStoppedAndTheBookWindowsClosed_OnlyWhenNoWorkIsKept(bool agreed)
    {
        var windows = Substitute.For<IWindowService>();
        windows.ConfirmOpenWorkAsync().Returns(agreed);
        var batch = Substitute.For<IBatchQueueProcessor>();

        Assert.Equal(agreed, await NewService(windows, batch).PrepareLibraryChangeAsync());

        await batch.Received(agreed ? 1 : 0).CancelBatchAsync();
        windows.Received(agreed ? 1 : 0).CloseGuardedWindows();
    }

    private static ApplicationRestartService NewService(IWindowService windows, IBatchQueueProcessor? batch = null) =>
        new(windows, AppDataLocation.UserDefault(), Substitute.For<IApplicationShutdown>(), batch ?? Substitute.For<IBatchQueueProcessor>());

    private sealed class CollectingSink : ILogEventSink
    {
        public List<LogEvent> Events { get; } = [];

        public void Emit(LogEvent logEvent) => Events.Add(logEvent);
    }

    private static ApplicationRestartService NewService(
        IApplicationShutdown shutdown, List<string> steps, TimeSpan shutdownTimeout, ILogger logger) =>
        new(
            Substitute.For<IWindowService>(), AppDataLocation.UserDefault(), shutdown, Substitute.For<IBatchQueueProcessor>(), shutdownTimeout,
            _ => steps.Add("spawn"), () => steps.Add("exit"), logger);

    [Theory]
    [InlineData(ShutdownLibraryWork.SettingsAndBackup)]
    [InlineData(ShutdownLibraryWork.Nothing)]
    public async Task ARestart_ShutsDownFirst_ThenSpawnsTheReplacement_ThenExits(ShutdownLibraryWork libraryWork)
    {
        var steps = new List<string>();
        var shutdown = Substitute.For<IApplicationShutdown>();
        shutdown.RunAsync(Arg.Any<ShutdownLibraryWork>()).Returns(call =>
        {
            steps.Add($"shutdown, {call.Arg<ShutdownLibraryWork>()}");
            return Task.CompletedTask;
        });

        var service = NewService(shutdown, steps, TimeSpan.FromSeconds(10), Serilog.Core.Logger.None);
        Assert.False(service.IsRestarting);

        await service.RestartAsync(libraryWork);

        Assert.Equal([$"shutdown, {libraryWork}", "spawn", "exit"], steps);
        Assert.True(service.IsRestarting);
    }

    [Fact]
    public async Task AShutdownPastItsTimeout_StillRestarts_AndLogsThatItDid()
    {
        var steps = new List<string>();
        var shutdown = Substitute.For<IApplicationShutdown>();
        shutdown.RunAsync(Arg.Any<ShutdownLibraryWork>()).Returns(new TaskCompletionSource().Task);
        var sink = new CollectingSink();
        using var logger = new LoggerConfiguration().WriteTo.Sink(sink).CreateLogger();

        await NewService(shutdown, steps, TimeSpan.FromMilliseconds(100), logger)
            .RestartAsync(ShutdownLibraryWork.SettingsAndBackup)
            .WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        Assert.Equal(["spawn", "exit"], steps);
        Assert.Contains(sink.Events, e =>
            e.Level == LogEventLevel.Warning && e.MessageTemplate.Text.Contains("did not finish", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AFailedShutdown_StillRestarts()
    {
        var steps = new List<string>();
        var shutdown = Substitute.For<IApplicationShutdown>();
        shutdown.RunAsync(Arg.Any<ShutdownLibraryWork>()).Returns(Task.FromException(new InvalidOperationException("the database is gone")));

        await NewService(shutdown, steps, TimeSpan.FromSeconds(10), Serilog.Core.Logger.None).RestartAsync(ShutdownLibraryWork.Nothing);

        Assert.Equal(["spawn", "exit"], steps);
    }
}
