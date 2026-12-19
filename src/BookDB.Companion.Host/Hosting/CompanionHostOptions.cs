using System;
using BookDB.Contracts;

namespace BookDB.Companion.Host.Hosting;

/// <summary>
/// How the listener is bound. These are fixed for the lifetime of a run — changing the port means
/// restarting the host — unlike the values in <see cref="ICompanionEnvironment"/>, which are read per call.
/// </summary>
public sealed record CompanionHostOptions
{
    /// <summary>A high port so binding never needs elevation. 0 lets the OS choose, which tests rely on.</summary>
    public int Port { get; init; } = 7443;

    /// <summary>
    /// False binds loopback only — nothing on the LAN can reach the host, and no firewall prompt appears.
    /// </summary>
    public bool BindAllInterfaces { get; init; } = true;

    /// <summary>Largest single message accepted; the phone sizes its frames to the same constant.</summary>
    public int MaxMessageBytes { get; init; } = CompanionLimits.MaxMessageBytes;

    /// <summary>
    /// How long an upload may go without a message before the desktop treats it as abandoned. The phone
    /// gives each frame sixty seconds of its own, so this is a backstop for the case its watchdog cannot
    /// reach — a phone that stopped without hanging up, on a link neither end has noticed is dead — and it
    /// is set clear of that budget so a slow upload still moving is never mistaken for a dead one.
    /// </summary>
    public TimeSpan UploadStallTimeout { get; init; } = TimeSpan.FromSeconds(120);
}
