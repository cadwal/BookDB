using System.IO;
using BookDB.Desktop.UpdateCheck;
using Xunit;

namespace BookDB.Desktop.Tests.UpdateCheck;

public class InstallChannelProviderTests
{
    private static readonly string LocalAppData =
        System.IO.Path.Combine("C:", "Users", "me", "AppData", "Local");

    [Fact]
    public void Detect_WingetPackageFolder_IsWinget()
    {
        // Built with Path.Combine so the separators match whichever OS runs the test.
        var exe = System.IO.Path.Combine(LocalAppData, "Microsoft", "WinGet", "Packages", "cadwal.BookDB_x", "bookdb.exe");
        Assert.Equal(InstallChannel.Winget,
            InstallChannelProvider.Detect(false, exe, appImagePath: null, LocalAppData, _ => false));
    }

    [Fact]
    public void Detect_WingetLinksShim_IsWinget()
    {
        var exe = System.IO.Path.Combine(LocalAppData, "Microsoft", "WinGet", "Links", "bookdb.exe");
        Assert.Equal(InstallChannel.Winget,
            InstallChannelProvider.Detect(false, exe, appImagePath: null, LocalAppData, _ => false));
    }

    [Fact]
    public void Detect_AppImageWithAmUpdaterSidecar_IsAppMan()
    {
        var appImage = "/opt/bookdb/bookdb.AppImage";
        // Build the expected sidecar path the way Detect does (Path.Combine on the AppImage's directory),
        // so the mock matches on Windows too — there Path.Combine yields a '\' separator. AppImage/AppMan
        // detection is Linux-only in practice, but the test must stay culture/OS-independent.
        var sidecar = Path.Combine(Path.GetDirectoryName(appImage)!, "AM-updater");
        Assert.Equal(InstallChannel.AppMan,
            InstallChannelProvider.Detect(
                hasPackageIdentity: false, processPath: appImage, appImagePath: appImage, localAppData: "",
                fileExists: p => p == sidecar));
    }

    [Fact]
    public void Detect_StandaloneAppImage_IsGitHub()
    {
        var appImage = "/home/me/Downloads/bookdb.AppImage";
        Assert.Equal(InstallChannel.GitHub,
            InstallChannelProvider.Detect(
                hasPackageIdentity: false, processPath: appImage, appImagePath: appImage, localAppData: "",
                fileExists: _ => false));
    }

    [Fact]
    public void Detect_PlainExecutable_IsGitHub()
    {
        Assert.Equal(InstallChannel.GitHub,
            InstallChannelProvider.Detect(false, @"C:\Apps\BookDB\bookdb.exe", null, LocalAppData, _ => false));
    }

    [Fact]
    public void Detect_PackageIdentity_IsStore()
    {
        Assert.Equal(InstallChannel.Store,
            InstallChannelProvider.Detect(
                true, @"C:\Program Files\WindowsApps\CadwalSE.BookDB_4.2.0.0_x64__wwbfdsrw5syva\BookDB.Desktop.exe",
                appImagePath: null, LocalAppData, _ => false));
    }

    /// <summary>Package identity is asked first, so a path that also matches another channel cannot win.</summary>
    [Fact]
    public void Detect_PackageIdentity_WinsOverAWingetPath()
    {
        var exe = System.IO.Path.Combine(LocalAppData, "Microsoft", "WinGet", "Packages", "cadwal.BookDB_x", "bookdb.exe");
        Assert.Equal(InstallChannel.Store,
            InstallChannelProvider.Detect(true, exe, appImagePath: null, LocalAppData, _ => false));
    }

    /// <summary>The real probe, in this test process: a test runner has no package identity.</summary>
    [Fact]
    public void Current_InAnUnpackagedProcess_IsNotStore()
    {
        Assert.NotEqual(InstallChannel.Store, new InstallChannelProvider().Current);
    }
}
