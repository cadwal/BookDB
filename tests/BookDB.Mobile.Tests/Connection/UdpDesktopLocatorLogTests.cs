using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using BookDB.Contracts;
using BookDB.Mobile.Connection;
using BookDB.Mobile.Diagnostics;
using BookDB.Mobile.Tests.Diagnostics;
using BookDB.TestSupport;
using Xunit;

namespace BookDB.Mobile.Tests.Connection;

/// <summary>
/// What the diagnostics log says about a search for the computer, over loopback so nothing leaves the
/// machine: each probe as it goes, each datagram that comes back and whether it was the paired computer's,
/// and a search that ended in silence.
/// </summary>
public sealed class UdpDesktopLocatorLogTests : IDisposable
{
    private readonly string _appData = Path.Combine(TestTemp.Root, $"bookdb_locate_log_{Guid.NewGuid():N}");
    private readonly CompanionDiagnostics _diagnostics;

    public UdpDesktopLocatorLogTests()
    {
        _diagnostics = new CompanionDiagnostics(_appData, "test") { Enabled = true };
    }

    public void Dispose()
    {
        _diagnostics.Dispose();
        Directory.Delete(_appData, recursive: true);
    }

    private UdpDesktopLocator Locator(TimeSpan timeout) => new([IPAddress.Loopback], timeout, _diagnostics.Logger);

    /// <summary>Answers one probe with a reply naming <paramref name="instanceId"/>.</summary>
    private static async Task AnswerOnceAsync(UdpClient responder, string instanceId, CancellationToken cancellationToken)
    {
        var probe = await responder.ReceiveAsync(cancellationToken);
        var port = ((IPEndPoint)responder.Client.LocalEndPoint!).Port;
        byte[] reply = Encoding.UTF8.GetBytes(new DiscoveryReply(instanceId, "127.0.0.1", port).Format());
        await responder.SendAsync(reply, probe.RemoteEndPoint, cancellationToken);
    }

    [Fact]
    public async Task AnAnswer_IsLoggedWithTheProbeThatAskedForIt()
    {
        using var responder = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        var port = ((IPEndPoint)responder.Client.LocalEndPoint!).Port;
        var answering = AnswerOnceAsync(responder, "instance-1", TestContext.Current.CancellationToken);

        var reply = await Locator(TimeSpan.FromSeconds(3))
            .LocateAsync("instance-1", port, TestContext.Current.CancellationToken);
        await answering;

        Assert.NotNull(reply);
        var written = CompanionDiagnosticsTests.Written(_diagnostics);
        Assert.Contains($"Probe sent to 127.0.0.1:{port}", written);
        Assert.Contains($"reply true, paired computer true, offers 127.0.0.1:{port}", written);
        Assert.DoesNotContain("No reply", written);
    }

    [Fact]
    public async Task AnotherComputersAnswer_IsLoggedAsNotThePairedOne()
    {
        using var responder = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        var port = ((IPEndPoint)responder.Client.LocalEndPoint!).Port;
        var answering = AnswerOnceAsync(responder, "someone-else", TestContext.Current.CancellationToken);

        var reply = await Locator(TimeSpan.FromMilliseconds(750))
            .LocateAsync("instance-1", port, TestContext.Current.CancellationToken);
        await answering;

        Assert.Null(reply);
        var written = CompanionDiagnosticsTests.Written(_diagnostics);
        Assert.Contains("reply true, paired computer false", written);
        Assert.Contains("No reply within 750 ms", written);
    }

    [Fact]
    public async Task Silence_IsLoggedAsNoReplyWithinTheTimeout()
    {
        // Bound and never read: the probe arrives and nothing answers, which is a dropped reply, not a reset.
        using var silent = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        var port = ((IPEndPoint)silent.Client.LocalEndPoint!).Port;

        var reply = await Locator(TimeSpan.FromMilliseconds(500))
            .LocateAsync("instance-1", port, TestContext.Current.CancellationToken);

        Assert.Null(reply);
        var written = CompanionDiagnosticsTests.Written(_diagnostics);
        Assert.Contains($"Probe sent to 127.0.0.1:{port}", written);
        Assert.Contains("No reply within 500 ms", written);
        Assert.DoesNotContain("Receive reset", written);
    }

    /// <summary>Windows reports a closed port as a reset on the next receive. Where the operating system says
    /// nothing, there is no reset to tell apart from silence, and the test is skipped.</summary>
    [Fact]
    public async Task AClosedPort_IsLoggedAsAResetBesideTheSilence()
    {
        int port;
        using (var closed = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)))
            port = ((IPEndPoint)closed.Client.LocalEndPoint!).Port;
        Assert.SkipUnless(await ReportsResetAsync(port), "This operating system does not report a closed UDP port.");

        var reply = await Locator(TimeSpan.FromMilliseconds(500))
            .LocateAsync("instance-1", port, TestContext.Current.CancellationToken);

        Assert.Null(reply);
        var written = CompanionDiagnosticsTests.Written(_diagnostics);
        Assert.Contains($"Receive reset ({SocketError.ConnectionReset})", written);
        Assert.Contains("No reply within 500 ms", written);
    }

    private static async Task<bool> ReportsResetAsync(int port)
    {
        using var prober = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        await prober.SendAsync(new byte[] { 1 }, new IPEndPoint(IPAddress.Loopback, port));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(1));
        try
        {
            await prober.ReceiveAsync(timeout.Token);
            return false;
        }
        catch (SocketException exception)
        {
            return exception.SocketErrorCode == SocketError.ConnectionReset;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }
}
