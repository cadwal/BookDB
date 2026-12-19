using System;
using System.IO;
using System.Linq;
using BookDB.Desktop.Companion;
using BookDB.TestSupport;
using Microsoft.Extensions.Logging;
using Xunit;

namespace BookDB.Desktop.Tests.Companion;

/// <summary>
/// The switch over the companion's diagnostic log. Off, nothing the companion logs reaches the file, which is
/// what keeps the log as it was before the switch existed; on, its Debug lines do, without a restart.
/// </summary>
public sealed class CompanionDiagnosticsTests : IDisposable
{
    private readonly string _logs = Path.Combine(TestTemp.Root, $"bookdb_diag_{Guid.NewGuid():N}");

    public void Dispose()
    {
        try
        {
            Directory.Delete(_logs, recursive: true);
        }
        catch (IOException)
        {
            // Best effort.
        }
    }

    private string Written() => Directory.Exists(_logs)
        ? string.Concat(Directory.GetFiles(_logs).Select(File.ReadAllText))
        : string.Empty;

    private CompanionDiagnostics New(bool enabled) => new(Path.Combine(_logs, "companion.log"), enabled);

    [Fact]
    public void Off_TheCompanionWritesNothing()
    {
        using (var diagnostics = New(enabled: false))
        {
            diagnostics.Provider.CreateLogger("BookDB.Companion.Host.Discovery.DiscoveryBeacon")
                .LogWarning("Discovery could not bind UDP port {Port}", 7443);
        }

        Assert.DoesNotContain("7443", Written());
    }

    [Fact]
    public void On_ItsDebugLinesReachTheFile()
    {
        using (var diagnostics = New(enabled: true))
        {
            diagnostics.Provider.CreateLogger("BookDB.Companion.Host.Hosting.CompanionHost")
                .LogDebug("Companion listening on TCP port {Port}", 7443);
        }

        Assert.Contains("Companion listening on TCP port 7443", Written());
    }

    /// <summary>The host takes its loggers once, at start; turning the switch on must reach them as they are.</summary>
    [Fact]
    public void TurnedOnLater_ALoggerAlreadyHandedOutStartsWriting()
    {
        using (var diagnostics = New(enabled: false))
        {
            var logger = diagnostics.Provider.CreateLogger("BookDB.Companion.Host.Hosting.CompanionHost");
            logger.LogDebug("before {Mark}", "first");

            diagnostics.Enabled = true;
            logger.LogDebug("after {Mark}", "second");
        }

        var written = Written();
        Assert.DoesNotContain("first", written);
        Assert.Contains("second", written);
    }

    /// <summary>Anything on the network can make the companion log a line, so the log must not grow with it.</summary>
    [Fact]
    public void AFloodOfLines_KeepsTheLatestInTwoFilesOfAMegabyte()
    {
        const int Megabyte = 1024 * 1024;
        using (var diagnostics = New(enabled: true))
        {
            var logger = diagnostics.Provider.CreateLogger("BookDB.Companion.Host.Discovery.DiscoveryBeacon");
            var filler = new string('x', 1024);
            for (int line = 0; line < 4 * 1024; line++)
                logger.LogDebug("Datagram {Line} {Filler}", line, filler);
            logger.LogDebug("The last {Mark}", "line");
        }

        var files = new DirectoryInfo(_logs).GetFiles();
        Assert.Equal(2, files.Length);
        Assert.All(files, file => Assert.InRange(file.Length, 1, Megabyte + 2048));
        Assert.Contains("The last line", Written());
    }
}
