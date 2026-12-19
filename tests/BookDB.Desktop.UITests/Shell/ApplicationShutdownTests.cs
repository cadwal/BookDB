using System.Threading;
using System.Threading.Tasks;
using BookDB.Desktop.Companion;
using BookDB.Desktop.Startup;
using BookDB.Desktop.UITests.Harness;
using BookDB.Desktop.Shell;
using BookDB.Desktop.Windows;
using BookDB.Logic.Library;
using BookDB.Logic.Lookups;
using BookDB.Models.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace BookDB.Desktop.UITests.Shell;

/// <summary>
/// The shutdown a close and a restart share, over the app's real services: the window's settings reach the
/// library, the companion's listener stops, and the auto-backup is weighed only when the restart asks for it.
/// </summary>
public class ApplicationShutdownTests : HeadlessTest
{
    [Theory]
    [InlineData(ShutdownLibraryWork.SettingsAndBackup, true, true)]
    [InlineData(ShutdownLibraryWork.Settings, true, false)]
    [InlineData(ShutdownLibraryWork.Nothing, false, false)]
    public async Task TheShutdown_StopsTheListener_AndWritesOnlyWhatItIsAskedTo(
        ShutdownLibraryWork libraryWork, bool persistsSettings, bool weighsBackup)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await RunUi(async () =>
        {
            var backupService = Substitute.For<IBackupService>();
            using var host = TestHost.Create(s =>
            {
                s.AddSingleton(Substitute.For<IWindowService>());
                s.AddSingleton(backupService);
            });
            var viewModel = host.Resolve<MainWindowViewModel>();
            await viewModel.InitializeAsync(cancellationToken);
            viewModel.WindowWidth = 1234;

            var companion = host.Resolve<CompanionHostManager>();
            await companion.ApplyAsync(new CompanionOptions { Enabled = true, Port = 0 }, cancellationToken);
            var listener = companion.RunningHost!;
            Assert.True(listener.IsRunning);

            await host.Resolve<IApplicationShutdown>().RunAsync(libraryWork);

            Assert.Equal(
                persistsSettings ? "1234" : null,
                await host.Resolve<ISettingsService>().GetAsync("WindowWidth", cancellationToken));
            Assert.Null(companion.RunningHost);
            Assert.False(listener.IsRunning);
            await backupService.Received(weighsBackup ? 1 : 0).ShouldAutoBackupAsync(Arg.Any<CancellationToken>());
        });
    }

    [Fact]
    public async Task ALibraryThatWasNeverOpened_KeepsItsSettings_AndIsNotBackedUp()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await RunUi(async () =>
        {
            var backupService = Substitute.For<IBackupService>();
            using var host = TestHost.Create(s =>
            {
                s.AddSingleton(Substitute.For<IWindowService>());
                s.AddSingleton(backupService);
            });
            var settings = host.Resolve<ISettingsService>();
            await settings.SetAsync("WindowWidth", "1234", cancellationToken);
            await settings.SetAsync("LastSelectedCollectionIds", "1,2", cancellationToken);

            await host.Resolve<IApplicationShutdown>().RunAsync(ShutdownLibraryWork.SettingsAndBackup);

            Assert.Equal("1234", await settings.GetAsync("WindowWidth", cancellationToken));
            Assert.Equal("1,2", await settings.GetAsync("LastSelectedCollectionIds", cancellationToken));
            await backupService.DidNotReceive().ShouldAutoBackupAsync(Arg.Any<CancellationToken>());
        });
    }

    [Fact]
    public async Task AShutdownAskedForWhileTheWindowsClose_IsTheOneUnderWay()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await RunUi(async () =>
        {
            var windowService = Substitute.For<IWindowService>();
            using var host = TestHost.Create(s => s.AddSingleton(windowService));
            await host.Resolve<MainWindowViewModel>().InitializeAsync(cancellationToken);
            var shutdown = host.Resolve<IApplicationShutdown>();
            var closes = 0;
            Task? asked = null;
            windowService.When(service => service.CloseAllSecondaryWindows()).Do(_ =>
            {
                if (++closes == 1)
                    asked = shutdown.RunAsync(ShutdownLibraryWork.Settings);
            });

            var first = shutdown.RunAsync(ShutdownLibraryWork.Settings);
            await first;

            Assert.Same(first, asked);
            Assert.Equal(1, closes);
        });
    }

    [Fact]
    public async Task ASecondShutdown_IsTheFirst()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await RunUi(async () =>
        {
            var backupService = Substitute.For<IBackupService>();
            using var host = TestHost.Create(s =>
            {
                s.AddSingleton(Substitute.For<IWindowService>());
                s.AddSingleton(backupService);
            });
            await host.Resolve<MainWindowViewModel>().InitializeAsync(cancellationToken);
            var shutdown = host.Resolve<IApplicationShutdown>();

            var first = shutdown.RunAsync(ShutdownLibraryWork.SettingsAndBackup);
            var second = shutdown.RunAsync(ShutdownLibraryWork.Settings);
            await first;

            Assert.Same(first, second);
            await backupService.Received(1).ShouldAutoBackupAsync(Arg.Any<CancellationToken>());
        });
    }
}
