using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using BookDB.Companion.Host.Discovery;
using BookDB.Desktop.Localization;
using BookDB.Desktop.Windows;
using BookDB.Help;
using BookDB.Models.Configuration;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Serilog;

namespace BookDB.Desktop.Companion;

public sealed partial class SettingsCompanionTabViewModel : ObservableObject
{
    private const int MinPort = 1025;
    private const int MaxPort = 65535;

    private readonly CompanionHostManager _manager;
    private readonly IWindowService _windowService;
    private readonly IFirewallProbe _firewallProbe;
    private readonly FirewallKind _firewall;
    private readonly bool _isStoreInstall;

    public SettingsCompanionTabViewModel(
        CompanionHostManager manager, IWindowService windowService, bool isStoreInstall = false,
        IFirewallProbe? firewallProbe = null)
    {
        _manager = manager;
        _windowService = windowService;
        _isStoreInstall = isStoreInstall;
        _firewallProbe = firewallProbe ?? new SystemFirewallProbe();
        _firewall = _firewallProbe.Detect();
    }

    /// <summary>True when the port box is shown read-only: a Store install binds the packaged port.</summary>
    public bool IsPortFixed => _manager.FixedPort is not null;

    /// <summary>The paired-device list lives in Maintenance; this is just a way in from where it is configured.</summary>
    [RelayCommand]
    private Task ManageDevicesAsync() => _windowService.ShowMaintenanceDialogAsync();

    [RelayCommand]
    private void OpenCompanionHelp() => _windowService.OpenHelpWindow(HelpTab.Companion);

    /// <summary>
    /// What to say about the firewall, or null when there is nothing to say. Windows gets the prompt it is
    /// about to show; a Linux box running ufw or firewalld gets the ports and the command, because nothing
    /// there will ask and a blocked port is otherwise indistinguishable from a phone that simply will not pair.
    /// </summary>
    // An emptied box is mid-edit, not a request for a portless command: fall back to what is actually saved
    // so the hint keeps naming a real port instead of blinking out while the user retypes.
    public string? FirewallHintText
    {
        get
        {
            int port = Port ?? _manager.Current.Port;
            return DescribeFirewallHint(
                _firewall, _firewallProbe.InspectPort(port), port, LocalAddresses.LocalSubnet(), _isStoreInstall);
        }
    }

    public bool HasFirewallHint => FirewallHintText is not null;

    /// <summary>True after a Save where the host was asked to start but couldn't, so the dialog stays open.</summary>
    public bool StartFailed { get; private set; }

    [ObservableProperty]
    private bool _isEnabled;

    // Nullable because the control's Value is decimal? and an emptied box is null. Binding that into a
    // non-nullable int threw on the way through, so clearing a field to retype it crashed the dialog.
    // The firewall hint quotes the port, so editing it has to rewrite the command the hint tells you to run.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FirewallHintText))]
    [NotifyPropertyChangedFor(nameof(HasFirewallHint))]
    private int? _port = 7443;

    [ObservableProperty]
    private int? _maxLongEdgePx = 1600;

    [ObservableProperty]
    private int? _jpegQuality = 80;

    [ObservableProperty]
    private string _statusText = Resources.Settings_Companion_StatusOff;

    [ObservableProperty]
    private string? _validationError;

    /// <summary>True when Save has a blocking message to show inline, gating its display.</summary>
    public bool HasValidationError => !string.IsNullOrEmpty(ValidationError);

    /// <summary>The refusal, carrying the bounds it is refusing against so the range lives in one place.</summary>
    public static string PortInvalidMessage => string.Format(
        CultureInfo.CurrentCulture, Resources.Settings_Companion_PortInvalid, MinPort, MaxPort);

    partial void OnValidationErrorChanged(string? value) => OnPropertyChanged(nameof(HasValidationError));

    /// <summary>
    /// Gates <see cref="SaveAsync"/>, mirroring the Database tab. Only the port refuses: it is the one value
    /// the host must actually bind, and clamping a port the user typed hands back one they never chose — the
    /// phone then cannot reach a door they believe they opened. The two capture knobs keep their clamp, where
    /// a bound of 4000 px instead of 9000 is invisible and harmless.
    /// </summary>
    public bool ValidateForSave()
    {
        ValidationError = null;
        if (Port is { } port && port is < MinPort or > MaxPort)
        {
            ValidationError = PortInvalidMessage;
            return false;
        }
        return true;
    }

    public void Load()
    {
        var options = _manager.Current;
        IsEnabled = options.Enabled;
        Port = _manager.EffectivePort;
        MaxLongEdgePx = options.MaxLongEdgePx;
        JpegQuality = options.JpegQuality;
        StatusText = DescribeStatus(_manager.Status);
    }

    public async Task SaveAsync(CancellationToken ct = default)
    {
        StartFailed = false;

        // Settle the fields first, so the box always shows what was attempted even if starting the host throws.
        // A blank field is not a value: it falls back to the one in effect, and the refill is what tells the
        // user an empty field changed nothing.
        var current = _manager.Current;
        Port = IsPortFixed ? _manager.EffectivePort : Port ?? current.Port;
        MaxLongEdgePx = Math.Clamp(MaxLongEdgePx ?? current.MaxLongEdgePx, 200, 4000);
        JpegQuality = Math.Clamp(JpegQuality ?? current.JpegQuality, 1, 100);

        try
        {
            var status = await _manager.ApplyAsync(
                new CompanionOptions
                {
                    Enabled = IsEnabled,
                    Port = IsPortFixed ? current.Port : Port.Value,
                    MaxLongEdgePx = MaxLongEdgePx.Value,
                    JpegQuality = JpegQuality.Value,
                    InstanceId = current.InstanceId,
                    DiagnosticsEnabled = current.DiagnosticsEnabled,
                },
                ct);

            StartFailed = status.State == CompanionHostState.Failed;
            StatusText = DescribeStatus(status);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "SettingsCompanionTabViewModel: SaveAsync failed");
        }
    }

    /// <summary>
    /// Null means say nothing — the common Linux desktop with no firewall running. Both Linux hints ask for
    /// UDP as well as TCP on the one port: opening only TCP leaves pairing and browsing working and
    /// rediscovery quietly dead, which surfaces much later as an intermittent fault.
    ///
    /// The wording tracks what we can actually see. Telling someone no device can connect while their rules
    /// plainly allow the port is worse than saying nothing: it is the sort of wrong that teaches people to
    /// stop reading the hint. So a firewall whose rules we can read and that already allows both protocols
    /// says so and asks for nothing; one we cannot read offers the commands as something to try, not as a
    /// diagnosis.
    /// </summary>
    public static string? DescribeFirewallHint(
        FirewallKind firewall, FirewallPortState ports, int port, string? subnet, bool isStoreInstall = false)
    {
        // Windows asks nothing of a packaged app: the package's declared rule is the whole of it, which is why
        // a Store install's port is fixed.
        if (firewall == FirewallKind.WindowsPrompt && isStoreInstall)
        {
            return string.Format(
                CultureInfo.CurrentCulture, Resources.Settings_Companion_FirewallHintStore,
                CompanionHostManager.PackagedPort);
        }

        // The rule is scoped to the network the phone is on rather than opening the port to everyone, which
        // is also what the Help topic tells people to do. A machine we cannot read a subnet from has no
        // usable address at all, so the companion is not running on it either; the documented example keeps
        // the command copyable in that case rather than leaving a hole in the middle of it.
        string network = subnet ?? "192.168.1.0/24";

        if (firewall is FirewallKind.Ufw or FirewallKind.Firewalld && ports == FirewallPortState.Open)
        {
            return string.Format(
                CultureInfo.CurrentCulture, Resources.Settings_Companion_FirewallHintOpen,
                FirewallName(firewall), port);
        }

        return firewall switch
        {
            FirewallKind.WindowsPrompt => Resources.Settings_Companion_FirewallHint,
            FirewallKind.MacPrompt => Resources.Settings_Companion_FirewallHintMac,
            FirewallKind.Ufw => string.Format(
                CultureInfo.CurrentCulture,
                ports == FirewallPortState.Closed
                    ? Resources.Settings_Companion_FirewallHintUfw
                    : Resources.Settings_Companion_FirewallHintUfwUnknown,
                port, network),
            FirewallKind.Firewalld => string.Format(
                CultureInfo.CurrentCulture,
                ports == FirewallPortState.Closed
                    ? Resources.Settings_Companion_FirewallHintFirewalld
                    : Resources.Settings_Companion_FirewallHintFirewalldUnknown,
                port),
            _ => null,
        };
    }

    /// <summary>The name the user types, so it is never translated.</summary>
    private static string FirewallName(FirewallKind firewall) =>
        firewall == FirewallKind.Ufw ? "ufw" : "firewalld";

    public static string DescribeStatus(CompanionHostStatus status) => status.State switch
    {
        CompanionHostState.Running => string.Format(
            CultureInfo.CurrentCulture, Resources.Settings_Companion_StatusRunning, status.Endpoint),
        CompanionHostState.Failed => string.Format(
            CultureInfo.CurrentCulture, Resources.Settings_Companion_StatusFailed, status.Error),
        _ => Resources.Settings_Companion_StatusOff,
    };
}
