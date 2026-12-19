using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using BookDB.Contracts;
using Serilog;

namespace BookDB.Mobile.Connection;

/// <summary>Broadcasts a probe naming the paired computer and takes the first unicast answer that names it
/// back. Plain UDP in both directions — nothing is joined or listened for multicast, so no Android multicast
/// lock is involved.</summary>
public sealed class UdpDesktopLocator : IDesktopLocator
{
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(2);

    private readonly IReadOnlyList<IPAddress>? _destinations;
    private readonly TimeSpan _timeout;
    private readonly ILogger _log;

    /// <param name="destinations">Where to send the probe; by default every local broadcast address.</param>
    /// <param name="timeout">How long to wait for an answer; <see cref="DefaultTimeout"/> when null.</param>
    /// <param name="log">The companion log; silent when null.</param>
    public UdpDesktopLocator(
        IReadOnlyList<IPAddress>? destinations = null, TimeSpan? timeout = null, ILogger? log = null)
    {
        _destinations = destinations;
        _timeout = timeout ?? DefaultTimeout;
        _log = log ?? Serilog.Core.Logger.None;
    }

    public async Task<DiscoveryReply?> LocateAsync(
        string instanceId, int port, CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(instanceId) || port is <= 0 or > 65535)
            return null;

        using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        socket.EnableBroadcast = true;
        socket.Bind(new IPEndPoint(IPAddress.Any, 0));

        byte[] probe = Encoding.UTF8.GetBytes(new DiscoveryProbe(instanceId).Format());
        foreach (var destination in _destinations ?? BroadcastAddresses.Local())
        {
            try
            {
                await socket.SendToAsync(probe, SocketFlags.None, new IPEndPoint(destination, port), ct);
                _log.Debug("Probe sent to {Destination}:{Port}", destination, port);
            }
            catch (SocketException ex)
            {
                // One unreachable interface must not stop the probe going out on the others.
                _log.Debug("Probe to {Destination}:{Port} not sent: {SocketError}", destination, port, ex.SocketErrorCode.ToString());
            }
        }

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(_timeout);

        byte[] buffer = new byte[DiscoveryProtocol.MaxDatagramBytes];
        var anySender = new IPEndPoint(IPAddress.Any, 0);

        // The deadline is checked here as well as awaited on: a socket that has taken an ICMP error can fail
        // its receives outright, and without this the retry below would spin instead of giving up.
        while (!deadline.IsCancellationRequested)
        {
            SocketReceiveFromResult received;
            try
            {
                received = await socket.ReceiveFromAsync(buffer, SocketFlags.None, anySender, deadline.Token);
            }
            catch (OperationCanceledException)
            {
                if (!ct.IsCancellationRequested)
                    LogTimeout();
                return null;
            }
            catch (SocketException ex)
            {
                // A computer that has stopped listening answers with an ICMP "port unreachable", which the OS
                // hands back here as a reset on the *next* receive instead of as silence. Both mean "no answer
                // from that address"; keep listening until the deadline in case another one replies.
                _log.Debug("Receive reset ({SocketError}): a destination has nothing listening", ex.SocketErrorCode.ToString());
                continue;
            }

            string text = Encoding.UTF8.GetString(buffer, 0, received.ReceivedBytes);
            bool isReply = DiscoveryReply.TryParse(text, out var reply);
            bool isOurs = isReply && string.Equals(reply.InstanceId, instanceId, StringComparison.Ordinal);
            _log.Debug(
                "Datagram from {Source}: reply {IsReply}, paired computer {IsOurs}, offers {Host}:{OfferedPort}",
                received.RemoteEndPoint, isReply, isOurs, reply.Host, reply.Port);
            if (isOurs)
                return reply;
        }

        LogTimeout();
        return null;
    }

    private void LogTimeout() =>
        _log.Debug("No reply within {TimeoutMilliseconds} ms", (int)_timeout.TotalMilliseconds);
}
