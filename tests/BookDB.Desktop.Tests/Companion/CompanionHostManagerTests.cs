using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using BookDB.Companion.Host.Devices;
using BookDB.Companion.Host.Discovery;
using BookDB.Companion.Host.Hosting;
using BookDB.Companion.Host.Pairing;
using BookDB.Desktop.Companion;
using BookDB.Desktop.Library;
using BookDB.Desktop.Localization;
using BookDB.Desktop.Startup;
using BookDB.Desktop.UpdateCheck;
using BookDB.Desktop.Windows;
using BookDB.Logic.Companion;
using BookDB.Models.Configuration;
using BookDB.TestSupport;
using NSubstitute;
using Xunit;

namespace BookDB.Desktop.Tests.Companion;

/// <summary>
/// The desktop's ownership of the companion host: enabling starts a real listener and mints a lasting
/// instance id, disabling stops it, a port already in use fails without throwing, and the whole thing is
/// driven off the saved settings both at Save and at startup.
/// </summary>
public sealed class CompanionHostManagerTests : IDisposable
{
    private readonly string _dir = Path.Combine(TestTemp.Root, $"bookdb_mgr_{Guid.NewGuid():N}");
    private readonly string _configPath;
    private readonly BootstrapConfigService _bootstrap;

    public CompanionHostManagerTests()
    {
        Directory.CreateDirectory(_dir);
        _configPath = Path.Combine(_dir, "config.json");
        _bootstrap = new BootstrapConfigService(_configPath);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, recursive: true);
        }
        catch (IOException)
        {
            // Best effort.
        }
    }

    private sealed class FixedChannel(InstallChannel channel) : IInstallChannelProvider
    {
        public InstallChannel Current => channel;
    }

    private CompanionHostManager NewManager(
        InstallChannel channel = InstallChannel.GitHub, CompanionDiagnostics? diagnostics = null)
    {
        var appSettings = new AppSettings
        {
            Backend = DatabaseBackend.Sqlite,
            SqliteLibraryPath = Path.Combine(_dir, "My Library.db"),
            ConfigPath = _configPath,
        };
        var registry = new DeviceRegistry(CompanionPaths.CompanionDirectory(_configPath), TimeProvider.System);
        var pairing = new PairingService(registry, TimeProvider.System);
        var library = new CompanionLibrary(new StubPreview(), new StubBrowse(), new StubIntake(), new StubQueueStatus());

        return new CompanionHostManager(
            _bootstrap, registry, pairing, library, appSettings, TimeProvider.System, new FixedChannel(channel),
            diagnostics);
    }

    [Fact]
    public void TheDiagnosticsSwitch_IsSavedAndTakesEffectAtOnce()
    {
        using var diagnostics = new CompanionDiagnostics(Path.Combine(_dir, "logs", "companion.log"), enabled: false);
        var manager = NewManager(diagnostics: diagnostics);

        manager.SetDiagnosticsEnabled(true);

        Assert.True(diagnostics.Enabled);
        Assert.True(manager.Current.DiagnosticsEnabled);
        Assert.True(_bootstrap.Load().Companion.DiagnosticsEnabled);

        manager.SetDiagnosticsEnabled(false);

        Assert.False(diagnostics.Enabled);
        Assert.False(_bootstrap.Load().Companion.DiagnosticsEnabled);
    }

    [Fact]
    public void ALogFolderThatCannotBeOpened_IsNamedToTheUser_UntilItOpens()
    {
        var location = new AppDataLocation(_dir, IsOverride: true);
        var opened = new List<string>();
        var opens = false;
        var diagnostics = new CompanionDiagnosticsViewModel(NewManager(), location, target =>
        {
            opened.Add(target);
            if (!opens)
                throw new InvalidOperationException("no file manager");
        });

        diagnostics.OpenLogFolderCommand.Execute(null);

        Assert.Equal(
            string.Format(CultureInfo.CurrentCulture, Resources.Diagnostics_OpenLogFolderFailed, location.LogsFolderPath),
            diagnostics.ErrorMessage);

        opens = true;
        diagnostics.OpenLogFolderCommand.Execute(null);

        Assert.Null(diagnostics.ErrorMessage);
        Assert.Equal([location.LogsFolderPath, location.LogsFolderPath], opened);
    }

    private static CompanionOptions Enabled(int port) => new() { Enabled = true, Port = port };

    [Fact]
    public async Task ADisabledCompanionStaysStopped()
    {
        var manager = NewManager();

        await manager.StartupAsync();

        Assert.Equal(CompanionHostState.Stopped, manager.Status.State);
        Assert.Null(manager.RunningHost);
        Assert.Null(_bootstrap.Load().Companion.InstanceId);
    }

    [Fact]
    public async Task EnablingStartsAListenerAndMintsAnInstanceId()
    {
        var manager = NewManager();

        var status = await manager.ApplyAsync(Enabled(port: 0), TestContext.Current.CancellationToken);

        Assert.Equal(CompanionHostState.Running, status.State);
        Assert.NotNull(manager.RunningHost);
        Assert.True(manager.RunningHost!.IsRunning);
        Assert.False(string.IsNullOrEmpty(manager.Current.InstanceId));

        await manager.DisposeAsync();
    }

    [Fact]
    public async Task EnablingPersistsTheCompanionBlock()
    {
        var manager = NewManager();

        await manager.ApplyAsync(new CompanionOptions { Enabled = true, Port = 0, MaxLongEdgePx = 1200, JpegQuality = 65 }, TestContext.Current.CancellationToken);

        var saved = _bootstrap.Load().Companion;
        Assert.True(saved.Enabled);
        Assert.Equal(1200, saved.MaxLongEdgePx);
        Assert.Equal(65, saved.JpegQuality);
        Assert.False(string.IsNullOrEmpty(saved.InstanceId));

        await manager.DisposeAsync();
    }

    [Fact]
    public async Task DisablingStopsTheListener()
    {
        var manager = NewManager();
        await manager.ApplyAsync(Enabled(port: 0), TestContext.Current.CancellationToken);

        var status = await manager.ApplyAsync(new CompanionOptions { Enabled = false }, TestContext.Current.CancellationToken);

        Assert.Equal(CompanionHostState.Stopped, status.State);
        Assert.Null(manager.RunningHost);
        Assert.False(_bootstrap.Load().Companion.Enabled);
    }

    [Fact]
    public async Task TheInstanceIdIsMintedOnceAndKeptAcrossADisableAndReEnable()
    {
        var manager = NewManager();
        await manager.ApplyAsync(Enabled(port: 0), TestContext.Current.CancellationToken);
        string first = manager.Current.InstanceId!;

        await manager.ApplyAsync(new CompanionOptions { Enabled = false, InstanceId = first }, TestContext.Current.CancellationToken);
        await manager.ApplyAsync(new CompanionOptions { Enabled = true, Port = 0, InstanceId = first }, TestContext.Current.CancellationToken);

        Assert.Equal(first, manager.Current.InstanceId);

        await manager.DisposeAsync();
    }

    [Fact]
    public async Task APortAlreadyInUseFailsWithoutThrowingAndKeepsTheSettingEnabled()
    {
        // Bind the same address the host does (all interfaces), or the two sockets would not collide.
        using var occupier = new TcpListener(IPAddress.Any, 0);
        occupier.Start();
        int takenPort = ((IPEndPoint)occupier.LocalEndpoint).Port;

        var manager = NewManager();
        var status = await manager.ApplyAsync(Enabled(takenPort), TestContext.Current.CancellationToken);

        Assert.Equal(CompanionHostState.Failed, status.State);
        Assert.Null(manager.RunningHost);
        // The toggle stays on and is persisted, so the user can just change the port and save again.
        Assert.True(_bootstrap.Load().Companion.Enabled);
    }

    /// <summary>
    /// The packaged port is held for the test, so a host that binds it fails and one that binds the saved free
    /// port runs. Binding it for real would collide with a BookDB companion running on the same machine.
    /// </summary>
    [Fact]
    public async Task AStoreInstallBindsThePackagedPortWhateverIsSaved()
    {
        using var occupier = new TcpListener(IPAddress.Any, CompanionHostManager.PackagedPort);
        try
        {
            occupier.Start();
        }
        catch (SocketException)
        {
            // Something else on the machine already holds the port, which occupies it just as well.
        }

        var manager = NewManager(InstallChannel.Store);
        var status = await manager.ApplyAsync(Enabled(port: 0), TestContext.Current.CancellationToken);

        Assert.Equal(CompanionHostManager.PackagedPort, manager.EffectivePort);
        Assert.Equal(CompanionHostState.Failed, status.State);
        Assert.Equal(0, _bootstrap.Load().Companion.Port);
    }

    [Fact]
    public async Task AnUnpackagedInstallBindsTheSavedPort()
    {
        var manager = NewManager(InstallChannel.GitHub);
        var status = await manager.ApplyAsync(Enabled(port: 0), TestContext.Current.CancellationToken);

        Assert.Null(manager.FixedPort);
        Assert.Equal(0, manager.EffectivePort);
        Assert.Equal(CompanionHostState.Running, status.State);

        await manager.DisposeAsync();
    }

    /// <summary>The box shows the packaged port, read-only, and Save keeps the saved one for a zip or winget
    /// install sharing the same <c>config.json</c>.</summary>
    [Fact]
    public async Task SavingInAStoreInstallLeavesTheSavedPortAlone()
    {
        _bootstrap.Update(c => c.Companion = new CompanionOptions { Enabled = false, Port = 9000 });
        var tab = new SettingsCompanionTabViewModel(
            NewManager(InstallChannel.Store), Substitute.For<IWindowService>(), isStoreInstall: true,
            Substitute.For<IFirewallProbe>());

        tab.Load();
        Assert.True(tab.IsPortFixed);
        Assert.Equal(CompanionHostManager.PackagedPort, tab.Port);

        tab.Port = 9100;
        await tab.SaveAsync(TestContext.Current.CancellationToken);

        Assert.Equal(9000, _bootstrap.Load().Companion.Port);
        Assert.Equal(CompanionHostManager.PackagedPort, tab.Port);
    }

    [Fact]
    public async Task SavingInAnUnpackagedInstallSavesTheTypedPort()
    {
        _bootstrap.Update(c => c.Companion = new CompanionOptions { Enabled = false, Port = 9000 });
        var tab = new SettingsCompanionTabViewModel(
            NewManager(InstallChannel.GitHub), Substitute.For<IWindowService>(), isStoreInstall: false,
            Substitute.For<IFirewallProbe>());

        tab.Load();
        Assert.False(tab.IsPortFixed);
        Assert.Equal(9000, tab.Port);

        tab.Port = 9100;
        await tab.SaveAsync(TestContext.Current.CancellationToken);

        Assert.Equal(9100, _bootstrap.Load().Companion.Port);
    }

    /// <summary>Settings builds its options afresh on save; the diagnostics switch lives in Maintenance, and a
    /// save in Settings must not turn it off.</summary>
    [Fact]
    public async Task SavingTheSettingsTabKeepsTheDiagnosticsSwitch()
    {
        _bootstrap.Update(c => c.Companion = new CompanionOptions { Enabled = false, DiagnosticsEnabled = true });
        var tab = new SettingsCompanionTabViewModel(
            NewManager(), Substitute.For<IWindowService>(), isStoreInstall: false, Substitute.For<IFirewallProbe>());

        tab.Load();
        await tab.SaveAsync(TestContext.Current.CancellationToken);

        Assert.True(_bootstrap.Load().Companion.DiagnosticsEnabled);
    }

    [Fact]
    public async Task StartupBringsUpAHostThatWasLeftEnabled()
    {
        // A first run enables and persists; a fresh manager (a new app launch) must start it from the saved config.
        _bootstrap.Update(c => c.Companion = new CompanionOptions { Enabled = true, Port = 0, InstanceId = "abc" });

        var manager = NewManager();
        await manager.StartupAsync();

        Assert.Equal(CompanionHostState.Running, manager.Status.State);
        Assert.NotNull(manager.RunningHost);

        await manager.DisposeAsync();
    }

    private sealed class StubPreview : ICompanionPreviewService
    {
        public Task<IsbnPreviewResult> PreviewIsbnAsync(string isbn, CancellationToken ct = default)
            => Task.FromResult(new IsbnPreviewResult(false, null, null, null, IsbnPreviewOrigin.None));
    }

    private sealed class StubBrowse : ICompanionBrowseService
    {
        public Task<BrowsePage> BrowseAsync(string? search, int? collectionId, string? isbn, int? authorId, int skip, int take, CancellationToken ct = default)
            => Task.FromResult(new BrowsePage([], 0));

        public Task<IReadOnlyList<BrowseCollection>> GetCollectionsAsync(CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<BrowseCollection>>([]);

        public Task<BrowseDetail?> GetDetailAsync(int bookId, CancellationToken ct = default)
            => Task.FromResult<BrowseDetail?>(null);

        public Task<byte[]?> GetImageAsync(int bookId, int imageTypeId, CancellationToken ct = default)
            => Task.FromResult<byte[]?>(null);
    }

    private sealed class StubIntake : ICompanionIntakeService
    {
        public Task<CompanionIntakeResult> IntakeAsync(CompanionScanItem item, CancellationToken ct = default)
            => Task.FromResult(new CompanionIntakeResult(item.ClientItemId, CompanionIntakeOutcome.Failed, null, null, CompanionIntakeFailure.None));
    }

    private sealed class StubQueueStatus : ICompanionQueueStatusService
    {
        public Task<IReadOnlyList<CompanionQueueItemStatus>> GetStatusesAsync(IReadOnlyList<int> batchQueueItemIds, CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<CompanionQueueItemStatus>>([]);
    }
}
