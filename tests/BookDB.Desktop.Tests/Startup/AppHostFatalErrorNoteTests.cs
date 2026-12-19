using System;
using System.Globalization;
using System.IO;
using BookDB.Data;
using BookDB.Desktop.Localization;
using BookDB.Desktop.Startup;
using BookDB.TestSupport;
using Xunit;

namespace BookDB.Desktop.Tests.Startup;

/// <summary>
/// The crash note is written to the temp directory because the data directory may be what failed. When it
/// is, there is no log either, and a note that sends the user to one sends them to a file that does not exist.
/// </summary>
public sealed class AppHostFatalErrorNoteTests : IDisposable
{
    private const string LogPath = "/data/logs/bookdb-20261007.log";

    private readonly CultureInfo _uiCulture = CultureInfo.CurrentUICulture;
    private readonly string _folderPath = Path.Combine(TestTemp.Root, $"bookdb_crash_{Guid.NewGuid():N}");

    public void Dispose()
    {
        CultureInfo.CurrentUICulture = _uiCulture;
        try { Directory.Delete(_folderPath, recursive: true); }
        catch (IOException) { /* the run's temp root is swept as a whole */ }
        catch (UnauthorizedAccessException) { /* the run's temp root is swept as a whole */ }
    }

    private static Exception Thrown()
    {
        try
        {
            throw new UnauthorizedAccessException("Access to the path 'config.json.tmp' is denied.");
        }
        catch (Exception ex)
        {
            return ex;
        }
    }

    [Theory]
    [InlineData("en")]
    [InlineData("sv")]
    public void WithNoLog_TheNoteCarriesTheFullDetailsItself_WordedFromTheResources(string cultureName)
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(cultureName);
        var ex = Thrown();

        var note = AppHost.FatalErrorNote(ex, LogPath, logWritten: false);

        Assert.Equal(string.Format(Resources.Crash_Note_WithoutLog, LogPath, ex), note);
        Assert.Contains(nameof(Thrown), note, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("en")]
    [InlineData("sv")]
    public void WithALog_TheNoteNamesItAndKeepsToTheMessage_WordedFromTheResources(string cultureName)
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(cultureName);
        var ex = Thrown();

        var note = AppHost.FatalErrorNote(ex, LogPath, logWritten: true);

        Assert.Equal(string.Format(Resources.Crash_Note_WithLog, LogPath, ex.Message), note);
        Assert.DoesNotContain(nameof(Thrown), note, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void WithNoException_TheNoteSaysTheCauseIsUnknown(bool logWritten)
    {
        var note = AppHost.FatalErrorNote(null, LogPath, logWritten);

        Assert.EndsWith(Resources.Crash_Note_UnknownCause, note, StringComparison.Ordinal);
    }

    [Fact]
    public void TheNoteIsWordedInTheUiCulture()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
        var english = AppHost.FatalErrorNote(Thrown(), LogPath, logWritten: true);
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("sv");
        var swedish = AppHost.FatalErrorNote(Thrown(), LogPath, logWritten: true);

        Assert.NotEqual(english, swedish);
    }

    [Fact]
    public void WithALog_TheNoteIsStillWrittenAndIsTheFileOpened()
    {
        var location = new AppDataLocation(_folderPath, IsOverride: true);
        var logPath = location.LogPathFor(DateTime.Now);
        Directory.CreateDirectory(Path.GetDirectoryName(logPath)!);
        File.WriteAllText(logPath, "a day's log");

        var opened = AppHost.WriteCrashNote(Thrown(), location, _folderPath);

        Assert.NotEqual(logPath, opened);
        Assert.Equal(AppHost.FatalErrorNote(Thrown(), logPath, logWritten: true), File.ReadAllText(opened));
    }

    [Fact]
    public void WithNoLog_TheNoteIsWrittenWithTheDetails()
    {
        var location = new AppDataLocation(_folderPath, IsOverride: true);
        Directory.CreateDirectory(_folderPath);
        var ex = Thrown();

        var opened = AppHost.WriteCrashNote(ex, location, _folderPath);

        Assert.Equal(AppHost.FatalErrorNote(ex, location.LogPathFor(DateTime.Now), logWritten: false), File.ReadAllText(opened));
    }

    private static Exception UpgradeFailure(DatabaseUpgradeFailure failure, string? copyPath, string? folder) =>
        new InvalidOperationException(
            "startup",
            new DatabaseUpgradeFailedException(failure, copyPath, folder, new InvalidOperationException("no such table")));

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AFailedUpgradeWithACopy_NamesTheCopyFromTheResources(bool logWritten)
    {
        var ex = UpgradeFailure(DatabaseUpgradeFailure.MigrationFailed, "/data/maintenance-backups/pre-upgrade.db", null);

        var note = AppHost.FatalErrorNote(ex, LogPath, logWritten);

        Assert.Equal(
            string.Format(Resources.Startup_UpgradeFailedWithCopy, "/data/maintenance-backups/pre-upgrade.db", "no such table"),
            note);
    }

    [Fact]
    public void AFailedUpgradeWithNoCopy_SaysItIsTriedAgainFromTheResources()
    {
        var ex = UpgradeFailure(DatabaseUpgradeFailure.MigrationFailed, null, null);

        var note = AppHost.FatalErrorNote(ex, LogPath, logWritten: true);

        Assert.Equal(string.Format(Resources.Startup_UpgradeFailed, "no such table"), note);
    }

    [Fact]
    public void WhenTheCopyCouldNotBeWritten_TheNoteNamesTheFolderFromTheResources()
    {
        var ex = UpgradeFailure(DatabaseUpgradeFailure.CopyNotWritten, null, "/data/maintenance-backups");

        var note = AppHost.FatalErrorNote(ex, LogPath, logWritten: true);

        Assert.Equal(
            string.Format(Resources.Startup_UpgradeCopyNotWritten, "/data/maintenance-backups", "no such table"),
            note);
    }
}
