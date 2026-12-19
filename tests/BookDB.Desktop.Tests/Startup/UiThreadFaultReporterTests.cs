using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using BookDB.Desktop.Localization;
using BookDB.Desktop.Startup;
using BookDB.TestSupport;
using Serilog;
using Xunit;

namespace BookDB.Desktop.Tests.Startup;

/// <summary>
/// A fault on the UI thread fails the action, not the app. The static logger is swapped for one writing a file
/// of the test's own and put back after; the assembly runs serially, so nothing sees it meanwhile.
/// </summary>
public sealed class UiThreadFaultReporterTests : IDisposable
{
    private readonly ILogger _logger = Log.Logger;
    private readonly string _folderPath = Path.Combine(TestTemp.Root, $"bookdb_fault_{Guid.NewGuid():N}");
    private readonly List<(string Message, string Title)> _shown = [];
    private TaskCompletionSource _dismissed = new();

    public void Dispose()
    {
        Log.CloseAndFlush();
        Log.Logger = _logger;
        try { Directory.Delete(_folderPath, recursive: true); }
        catch (IOException) { /* the run's temp root is swept as a whole */ }
    }

    private AppDataLocation Location => new(_folderPath, IsOverride: true);

    private UiThreadFaultReporter Reporter() => new(Location, (message, title) =>
    {
        _shown.Add((message, title));
        return _dismissed.Task;
    });

    private static Exception Thrown()
    {
        try
        {
            throw new InvalidOperationException("a binding threw on the UI thread");
        }
        catch (Exception exception)
        {
            return exception;
        }
    }

    [Fact]
    public void AfterAFault_ALaterEventStillReachesTheLogFile()
    {
        var logPath = Path.Combine(_folderPath, "fault.log");
        Log.Logger = new LoggerConfiguration().WriteTo.File(logPath).CreateLogger();

        Reporter().Report(Thrown());
        Log.Warning("The event after the fault");
        Log.CloseAndFlush();

        var log = File.ReadAllText(logPath);
        Assert.Contains("a binding threw on the UI thread", log, StringComparison.Ordinal);
        Assert.Contains("The event after the fault", log, StringComparison.Ordinal);
    }

    [Fact]
    public void AFault_TellsTheUserTheActionFailedAndNamesTheLog()
    {
        Reporter().Report(Thrown());

        var (message, title) = Assert.Single(_shown);
        Assert.Equal(string.Format(Resources.Error_UnexpectedFault_Message, Location.LogPathFor(DateTime.Now)), message);
        Assert.Equal(Resources.Error_ActionFailed_Title, title);
    }

    [Fact]
    public void AFaultThatRepeats_ShowsOneMessageAtATime()
    {
        var reporter = Reporter();

        reporter.Report(Thrown());
        reporter.Report(Thrown());
        reporter.Report(Thrown());
        Assert.Single(_shown);

        _dismissed.SetResult();
        _dismissed = new TaskCompletionSource();
        reporter.Report(Thrown());

        Assert.Equal(2, _shown.Count);
    }

    [Fact]
    public void AMessageThatCannotBeShown_DoesNotStopTheNextOne()
    {
        var attempts = 0;
        var reporter = new UiThreadFaultReporter(Location, (_, _) =>
        {
            attempts++;
            throw new InvalidOperationException("no window to show it on");
        });

        reporter.Report(Thrown());
        reporter.Report(Thrown());

        Assert.Equal(2, attempts);
    }
}
