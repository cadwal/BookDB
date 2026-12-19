using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using BookDB.Companion.Host.Hosting;
using BookDB.Contracts;
using Grpc.Core;
using Microsoft.Extensions.Logging;
using Xunit;

namespace BookDB.Companion.Host.Tests.Hosting;

/// <summary>
/// What the companion tells the desktop's diagnostic log: both binds, a probe and its reply, and a connection
/// opening, being refused and closing. Whether any of it reaches the file is the desktop's switch, tested
/// there; here the provider records everything it is offered.
/// </summary>
public sealed class CompanionDiagnosticsLogTests
{
    private static async Task<bool> PumpUntilAsync(Func<bool> condition)
    {
        for (int i = 0; i < 60 && !condition(); i++)
            await Task.Delay(50, TestContext.Current.CancellationToken);
        return condition();
    }

    [Fact]
    public async Task TheBindsAProbeItsReplyAndARefusedConnection_AreLogged()
    {
        var log = new RecordingLoggerProvider();
        await using var harness = new CompanionHostHarness(diagnostics: log);
        await harness.StartWithDiscoveryAsync();
        int port = harness.Host.BoundPort;

        using (var prober = new UdpClient(AddressFamily.InterNetwork))
        {
            prober.Client.Bind(new IPEndPoint(IPAddress.Loopback, 0));
            byte[] probe = Encoding.UTF8.GetBytes(new DiscoveryProbe(harness.Environment.InstanceId).Format());
            await prober.SendAsync(probe, probe.Length, new IPEndPoint(IPAddress.Loopback, port));
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
            await prober.ReceiveAsync(timeout.Token);
        }

        using var stranger = CertificateFactory.CreateDeviceCertificate("stranger");
        await Assert.ThrowsAsync<RpcException>(async () => await harness.Connect(stranger).GetServerInfoAsync());
        await harness.Host.StopAsync(TestContext.Current.CancellationToken);

        bool Has(string text) => log.Entries.Any(entry => entry.Message.Contains(text, StringComparison.Ordinal));
        Assert.True(await PumpUntilAsync(() => Has("closed")), "no connection closed line");
        Assert.True(Has($"Companion listening on TCP port {port}"));
        Assert.True(Has($"Discovery listening on UDP port {port}"));
        Assert.True(Has("probe True, this instance True"));
        Assert.True(Has($"offered 127.0.0.1:{port}"));
        Assert.True(Has("opened from"));
        Assert.True(Has("refused: unknown or revoked device"));
        Assert.DoesNotContain(log.Entries, entry =>
            entry.Category.StartsWith("Microsoft", StringComparison.Ordinal) && entry.Level < LogLevel.Warning);
    }

    /// <summary>
    /// A fault in the library behind a call is logged by the gRPC server with its exception, whose text is
    /// whatever the failing code put there, a book's data included. The line stays, without that text.
    /// </summary>
    [Fact]
    public async Task AFailingIntake_IsLoggedWithoutTheExceptionsText()
    {
        const string BookData = "9780306406157 Secret Title";
        var log = new RecordingLoggerProvider();
        await using var harness = new CompanionHostHarness(diagnostics: log);
        harness.Intake.Handle = _ => throw new InvalidOperationException(BookData);
        await harness.StartAsync();
        using var device = harness.PairDevice("Phone");

        await Assert.ThrowsAsync<RpcException>(async () =>
            await harness.Connect(device).SubmitScanBatchAsync(OneBook()));
        await harness.Host.StopAsync(TestContext.Current.CancellationToken);

        Assert.Contains(log.Entries, entry =>
            entry.Level == LogLevel.Error
            && entry.Message.Contains(nameof(InvalidOperationException), StringComparison.Ordinal));
        Assert.DoesNotContain(log.Entries, entry =>
            (entry.Message + entry.Exception).Contains(BookData, StringComparison.Ordinal));
        Assert.DoesNotContain(log.Entries, entry =>
            !entry.Category.StartsWith("BookDB.Companion", StringComparison.Ordinal) && entry.Level < LogLevel.Error);
    }

    private static async IAsyncEnumerable<ScanUpload> OneBook()
    {
        yield return new ScanUpload
        {
            BatchId = "batch",
            ClientItemId = "aaa1",
            Header = new ScanItemHeader { Isbn = "9780306406157" },
        };
        await Task.CompletedTask;
    }

    [Fact]
    public async Task APortInUse_IsLoggedAsOneThatCouldNotBeBound()
    {
        using var occupant = new TcpListener(IPAddress.Loopback, 0);
        occupant.Start();
        int port = ((IPEndPoint)occupant.LocalEndpoint).Port;
        var log = new RecordingLoggerProvider();
        await using var harness = new CompanionHostHarness(diagnostics: log);

        await Assert.ThrowsAnyAsync<Exception>(() => harness.RestartOnAsync(port));

        Assert.Contains(log.Entries, entry =>
            entry.Message.Contains($"could not bind TCP port {port}", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AStartCalledOff_IsNotLoggedAsAPortThatCouldNotBeBound()
    {
        var log = new RecordingLoggerProvider();
        await using var harness = new CompanionHostHarness(diagnostics: log);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => harness.Host.StartAsync(new CancellationToken(canceled: true)));

        Assert.DoesNotContain(log.Entries, entry =>
            entry.Message.Contains("could not", StringComparison.Ordinal));
    }
}
