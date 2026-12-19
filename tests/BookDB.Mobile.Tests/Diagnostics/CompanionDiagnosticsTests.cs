using System;
using System.IO;
using System.Linq;
using BookDB.Mobile.Diagnostics;
using BookDB.TestSupport;
using Xunit;

namespace BookDB.Mobile.Tests.Diagnostics;

/// <summary>
/// The phone's diagnostics log. Off, it leaves nothing on the phone, not even an empty file; on, every line
/// the connection code writes reaches the file, including through a logger handed out before the switch
/// moved, and the switch outlives a restart.
/// </summary>
public sealed class CompanionDiagnosticsTests : IDisposable
{
    private readonly string _appData = Path.Combine(TestTemp.Root, $"bookdb_phone_diag_{Guid.NewGuid():N}");

    public void Dispose()
    {
        try
        {
            Directory.Delete(_appData, recursive: true);
        }
        catch (DirectoryNotFoundException)
        {
            // Nothing was written, which is what most of these tests are about.
        }
    }

    private CompanionDiagnostics New() => new(_appData, "4.2.0");

    /// <summary>Read the way the share sheet reads: alongside the logger that still has the file open.</summary>
    internal static string Written(CompanionDiagnostics diagnostics) => string.Concat(
        diagnostics.LogFiles.Select(path =>
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }));

    [Fact]
    public void ByDefault_TheSwitchIsOffAndNothingIsWritten()
    {
        using var diagnostics = New();

        diagnostics.Logger.Debug("Probe sent to {Destination}:{Port}", "192.168.1.255", 7443);

        Assert.False(diagnostics.Enabled);
        Assert.Empty(diagnostics.LogFiles);
        Assert.False(Directory.Exists(_appData));
    }

    [Fact]
    public void On_ALoggerHandedOutBeforehandWritesItsLines()
    {
        using var diagnostics = New();
        var logger = diagnostics.Logger;
        logger.Debug("before {Mark}", "first");

        diagnostics.Enabled = true;
        logger.Debug("Probe sent to {Destination}:{Port}", "192.168.1.255", 7443);

        var written = Written(diagnostics);
        Assert.DoesNotContain("first", written);
        Assert.Contains("Diagnostics on: BookDB 4.2.0", written);
        Assert.Contains("Probe sent to 192.168.1.255:7443", written);
    }

    [Fact]
    public void TurnedOff_NothingMoreIsWrittenAndTheLogStaysToBeShared()
    {
        using var diagnostics = New();
        diagnostics.Enabled = true;
        diagnostics.Logger.Debug("while {Mark}", "on");

        diagnostics.Enabled = false;
        diagnostics.Logger.Debug("after {Mark}", "off");

        var written = Written(diagnostics);
        Assert.Single(diagnostics.LogFiles);
        Assert.Contains("while on", written);
        Assert.Contains("Diagnostics off", written);
        Assert.DoesNotContain("after off", written);
    }

    /// <summary>A fault that only shows on a cold start is still caught: the switch is read before the first
    /// connection is tried.</summary>
    [Fact]
    public void TheSwitch_OutlivesARestart()
    {
        using (var first = New())
        {
            first.Enabled = true;
        }

        using (var second = New())
        {
            Assert.True(second.Enabled);
            second.Logger.Debug("after {Mark}", "restart");
            Assert.Contains("after restart", Written(second));
            second.Enabled = false;
        }

        using var third = New();
        Assert.False(third.Enabled);
    }

    /// <summary>A folder where the switch's file goes: neither writing the file nor deleting it can work.</summary>
    private string BlockedSwitch()
    {
        var path = Path.Combine(_appData, "diagnostics.on");
        File.Delete(path);
        Directory.CreateDirectory(path);
        return path;
    }

    [Fact]
    public void TurnedOnWhereItCannotBeSaved_TheSwitchStaysOff()
    {
        Directory.CreateDirectory(_appData);
        BlockedSwitch();
        using var diagnostics = New();

        diagnostics.Enabled = true;

        Assert.False(diagnostics.Enabled);
        Assert.Empty(diagnostics.LogFiles);
    }

    /// <summary>Shown off with its file left behind, it would be on again at the next start.</summary>
    [Fact]
    public void TurnedOffWhereItCannotBeSaved_TheSwitchStaysOnAndKeepsWriting()
    {
        using var diagnostics = New();
        diagnostics.Enabled = true;
        var blocked = BlockedSwitch();

        diagnostics.Enabled = false;
        diagnostics.Logger.Debug("still {Mark}", "writing");

        Assert.True(diagnostics.Enabled);
        Assert.Contains("still writing", Written(diagnostics));
        Directory.Delete(blocked);
    }

    [Fact]
    public void ALogThatCannotBeWritten_DoesNotStopTheApp()
    {
        Directory.CreateDirectory(_appData);
        File.WriteAllText(Path.Combine(_appData, "logs"), "a file where the log's folder goes");
        File.WriteAllBytes(Path.Combine(_appData, "diagnostics.on"), []);

        using var diagnostics = New();
        diagnostics.Logger.Debug("nowhere {Mark}", "to go");
        diagnostics.Enabled = false;

        Assert.False(diagnostics.Enabled);
        Assert.Empty(diagnostics.LogFiles);
    }
}
