using System;
using System.Threading;
using System.Threading.Tasks;
using BookDB.Companion.Host.Devices;
using BookDB.Companion.Host.Hosting;
using BookDB.Companion.Host.Pairing;
using BookDB.Desktop.Library;
using BookDB.Desktop.UpdateCheck;
using BookDB.Models.Configuration;
using Serilog;

namespace BookDB.Desktop.Companion;

public enum CompanionHostState
{
    Stopped,
    Running,

    /// <summary>Enabling failed — almost always the port being in use; the toggle stays on so the user can fix it.</summary>
    Failed,
}

public sealed record CompanionHostStatus(CompanionHostState State, string? Endpoint = null, string? Error = null)
{
    public static readonly CompanionHostStatus Stopped = new(CompanionHostState.Stopped);
}

/// <summary>
/// Owns the companion host for the life of the desktop process: keeps the current settings in memory (so
/// the handshake and the running host read them without disk access), and starts, stops or restarts the
/// listener when the user saves Settings or when the app launches with it already enabled.
/// </summary>
public sealed class CompanionHostManager : ICompanionConfig, ICompanionStatusReporter, IAsyncDisposable, IDisposable
{
    private readonly IBootstrapConfigService _bootstrapConfig;
    private readonly IDeviceRegistry _registry;
    private readonly IPairingService _pairing;
    private readonly CompanionLibrary _library;
    private readonly ICompanionEnvironment _environment;
    private readonly TimeProvider _clock;
    private readonly CompanionDiagnostics? _diagnostics;
    private readonly SemaphoreSlim _gate = new(1, 1);

    private CompanionHost? _host;

    public CompanionHostManager(
        IBootstrapConfigService bootstrapConfig,
        IDeviceRegistry registry,
        IPairingService pairing,
        CompanionLibrary library,
        AppSettings appSettings,
        TimeProvider clock,
        IInstallChannelProvider? installChannel = null,
        CompanionDiagnostics? diagnostics = null)
    {
        _bootstrapConfig = bootstrapConfig;
        _registry = registry;
        _pairing = pairing;
        _library = library;
        _clock = clock;
        _diagnostics = diagnostics;
        FixedPort = installChannel?.Current == InstallChannel.Store ? PackagedPort : null;
        Current = _bootstrapConfig.Load().Companion;
        // Built here rather than injected: the environment reads the live config off this manager, so having
        // the manager own it avoids a constructor cycle.
        _environment = new DesktopCompanionEnvironment(appSettings, this);
    }

    /// <summary>The port the Store package's firewall rule opens. A manifest is fixed when the package is built,
    /// so it can only declare the default; packaging/msix's manifest template names the same number.</summary>
    public static int PackagedPort { get; } = new CompanionOptions().Port;

    /// <summary>
    /// The port the host binds whatever the settings hold, or null when the user chooses it. A Store install is
    /// fixed to <see cref="PackagedPort"/>, the only one its firewall rule opens. The saved port is left alone,
    /// since <c>config.json</c> is shared with a zip or winget install of the same user.
    /// </summary>
    public int? FixedPort { get; }

    /// <summary>The port the host binds, or would bind once enabled.</summary>
    public int EffectivePort => FixedPort ?? Current.Port;

    public CompanionOptions Current { get; private set; }

    public CompanionHostStatus Status { get; private set; } = CompanionHostStatus.Stopped;

    public int PairedDeviceCount => _registry.Count;

    public event EventHandler? StatusChanged;

    /// <summary>Told from outside when the device list changes — pairing and removal happen in the dialogs,
    /// not here, and the status bar's device count has to follow them.</summary>
    public void NotifyDevicesChanged() => StatusChanged?.Invoke(this, EventArgs.Empty);

    /// <summary>The running host, for pairing — null unless the companion is up.</summary>
    public CompanionHost? RunningHost => _host;

    public IDeviceRegistry Registry => _registry;

    /// <summary>At launch, brings the host up if the saved settings say it should be. Failure is logged, not fatal.</summary>
    public async Task StartupAsync()
    {
        if (Current.Enabled)
        {
            await ApplyAsync(Current).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Persists the new settings and makes the running host match them: enabling starts it (minting the
    /// instance id and certificates on first use), disabling stops it, and a port change restarts it. The
    /// resulting <see cref="Status"/> is what Settings shows.
    /// </summary>
    public async Task<CompanionHostStatus> ApplyAsync(CompanionOptions options, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            // The instance id is minted the first time the companion is ever enabled and then never changes,
            // so a phone can keep recognising this desktop across restarts and address changes.
            if (options.Enabled && string.IsNullOrEmpty(options.InstanceId))
            {
                options.InstanceId = Guid.NewGuid().ToString("N");
            }

            _bootstrapConfig.Update(config => config.Companion = options);
            Current = options;

            await StopHostAsync().ConfigureAwait(false);

            if (!options.Enabled)
            {
                return Report(CompanionHostStatus.Stopped);
            }

            var host = new CompanionHost(
                new CompanionHostOptions { Port = EffectivePort, BindAllInterfaces = true },
                _registry,
                _pairing,
                _environment,
                _library,
                _clock,
                _diagnostics?.Provider);

            try
            {
                await host.StartAsync(ct).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                await host.DisposeAsync().ConfigureAwait(false);
                Log.Error(ex, "Companion host failed to start on port {Port}", EffectivePort);
                return Report(new CompanionHostStatus(CompanionHostState.Failed, Error: ex.Message));
            }

            _host = host;
            return Report(new CompanionHostStatus(CompanionHostState.Running, Endpoint: host.BoundPort.ToString()));
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Turns the companion's diagnostic log on or off, saved and in effect at once: a running host keeps
    /// its listener, since the switch decides what is written, not what is logged.</summary>
    public void SetDiagnosticsEnabled(bool enabled)
    {
        Current.DiagnosticsEnabled = enabled;
        _bootstrapConfig.Update(config => config.Companion.DiagnosticsEnabled = enabled);
        if (_diagnostics is not null)
        {
            _diagnostics.Enabled = enabled;
        }
    }

    private CompanionHostStatus Report(CompanionHostStatus status)
    {
        Status = status;
        StatusChanged?.Invoke(this, EventArgs.Empty);
        return status;
    }

    public async ValueTask DisposeAsync()
    {
        await StopHostAsync().ConfigureAwait(false);
        _gate.Dispose();
    }

    // The DI container disposes singletons synchronously; a service that is only IAsyncDisposable makes it
    // throw. Blocking here is safe — StopHostAsync only awaits Kestrel shutdown, not the caller's context.
    public void Dispose()
    {
        _host?.DisposeAsync().AsTask().GetAwaiter().GetResult();
        _host = null;
        _gate.Dispose();
    }

    private async Task StopHostAsync()
    {
        if (_host is not null)
        {
            await _host.DisposeAsync().ConfigureAwait(false);
            _host = null;
        }
    }
}
