using BookDB.Desktop.Startup;
using System;
using System.IO;
using Xunit;
using BookDB.TestSupport;

namespace BookDB.Desktop.Tests.Startup;

/// <summary>The folder every per-user file hangs off, and how the command line picks it.</summary>
public sealed class AppDataLocationTests
{
    private static readonly Func<string, string?> NoEnvironment = _ => null;

    [Fact]
    public void WithoutAnOverrideTheFilesLiveUnderTheUsersApplicationData()
    {
        var expected = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BookDB");

        var location = AppDataLocation.Resolve([], NoEnvironment);

        Assert.Equal(AppDataLocation.UserDefault(), location);
        Assert.Equal(expected, location.FolderPath);
        Assert.False(location.IsOverride);
    }

    [Fact]
    public void AnOverrideMovesThemAndIsVisibleToTheRestart()
    {
        var directory = Path.Combine(TestTemp.Root, $"bookdb_datadir_{Guid.NewGuid():N}");

        var location = AppDataLocation.Resolve([DataDirectoryOption.Argument, directory], NoEnvironment);

        Assert.Equal(Path.GetFullPath(directory), location.FolderPath);
        Assert.True(location.IsOverride);
    }

    [Fact]
    public void EveryFileItNamesIsInsideTheFolder()
    {
        var folder = Path.Combine(TestTemp.Root, "bookdb_files");
        var location = new AppDataLocation(folder, IsOverride: true);

        Assert.Equal(Path.Combine(folder, "config.json"), location.ConfigPath);
        Assert.Equal(Path.Combine(folder, "library.db"), location.LibraryPath);
        Assert.Equal(Path.Combine(folder, "update-check.json"), location.UpdateCheckStatePath);
        Assert.Equal(Path.Combine(folder, "maintenance-backups"), location.MaintenanceBackupsFolderPath);
        Assert.Equal(Path.Combine(folder, "logs"), location.LogsFolderPath);
        Assert.Equal(Path.Combine(folder, "logs", "bookdb-.log"), location.RollingLogPath);
        Assert.Equal(Path.Combine(folder, "logs", "companion.log"), location.CompanionLogPath);
    }

    [Fact]
    public void ADaysLogIsTheFileTheRollingSinkWritesThatDay()
    {
        var location = new AppDataLocation(Path.Combine(TestTemp.Root, "bookdb_logs"), IsOverride: false);

        Assert.Equal(
            Path.Combine(location.LogsFolderPath, "bookdb-20261013.log"),
            location.LogPathFor(new DateTime(2026, 10, 13, 23, 59, 0, DateTimeKind.Local)));
    }
}
