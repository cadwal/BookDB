using System;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using BookDB.Data.Interfaces;
using BookDB.Desktop.Shell;
using BookDB.Desktop.Startup;
using BookDB.Desktop.Windows;
using NSubstitute;
using Xunit;

namespace BookDB.Desktop.Tests.Startup;

/// <summary>What startup does while the configured server cannot be reached.</summary>
public sealed class StartupConnectionTests
{
    private readonly IWindowService _windowService = Substitute.For<IWindowService>();
    private readonly IApplicationRestartService _restartService = Substitute.For<IApplicationRestartService>();
    private int _probes;

    private Task<StartupConnectionOutcome> EstablishAsync(int failingProbes) => StartupConnection.EstablishAsync(
        _windowService,
        _restartService,
        _ => Task.FromResult(++_probes <= failingProbes
            ? ConnectionProbeResult.Failed(ConnectionProbeStatus.Unknown, "down")
            : ConnectionProbeResult.Succeeded("16.2", 1)),
        owner: null!);

    private void Choose(StartupFailureOutcome first, params StartupFailureOutcome[] then) =>
        _windowService.ShowStartupFailureDialogAsync(
                Arg.Any<ConnectionProbeResult>(), Arg.Any<Func<CancellationToken, Task<ConnectionProbeResult>>>(), Arg.Any<Window>())
            .Returns(first, then);

    private int DialogsShown()
    {
        var shown = 0;
        foreach (var call in _windowService.ReceivedCalls())
            if (call.GetMethodInfo().Name == nameof(IWindowService.ShowStartupFailureDialogAsync))
                shown++;
        return shown;
    }

    [Fact]
    public async Task AServerThatAnswers_AsksNothing()
    {
        Assert.Equal(StartupConnectionOutcome.Connected, await EstablishAsync(failingProbes: 0));
        Assert.Equal(0, DialogsShown());
    }

    [Fact]
    public async Task ARestartFromSettings_EndsTheRecovery_WithoutAskingAgain()
    {
        Choose(StartupFailureOutcome.OpenSettings, StartupFailureOutcome.Quit);
        _windowService.ShowSettingsAsync(Arg.Any<Window?>(), Arg.Any<SettingsSection?>()).Returns(_ =>
        {
            _restartService.IsRestarting.Returns(true);
            return Task.CompletedTask;
        });

        Assert.Equal(StartupConnectionOutcome.Restarting, await EstablishAsync(failingProbes: int.MaxValue));
        Assert.Equal(1, DialogsShown());
        Assert.Equal(1, _probes);
    }

    [Fact]
    public async Task SettingsClosedWithoutARestart_ProbesAgain()
    {
        Choose(StartupFailureOutcome.OpenSettings);

        Assert.Equal(StartupConnectionOutcome.Connected, await EstablishAsync(failingProbes: 1));
        Assert.Equal(2, _probes);
    }

    [Fact]
    public async Task SettingsThatCannotBeOpened_LeadsBackToTheDialog()
    {
        Choose(StartupFailureOutcome.OpenSettings, StartupFailureOutcome.Quit);
        _windowService.ShowSettingsAsync(Arg.Any<Window?>(), Arg.Any<SettingsSection?>())
            .Returns(Task.FromException(new InvalidOperationException("no window")));

        Assert.Equal(StartupConnectionOutcome.Quit, await EstablishAsync(failingProbes: int.MaxValue));
        Assert.Equal(2, DialogsShown());
    }
}
