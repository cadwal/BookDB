using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using BookDB.Mobile.Platform;
using BookDB.TestSupport;
using Xunit;

namespace BookDB.Mobile.Tests;

/// <summary>
/// The Android head must emit both an app bundle and an APK from one publish: Play accepts only the
/// bundle, the GitHub release carries only the APK, and a user may move between those channels. Nothing
/// at runtime depends on the packaging property, so no other test fails if it is changed back — a
/// release would simply stop producing one of the two artifacts, and the first sign of it would be a
/// release cut with nothing to upload.
/// </summary>
public class AndroidPackagingTests
{
    [Fact]
    public void AndroidHead_EmitsBothABundleAndAnApk()
    {
        var declared = PropertyValue("AndroidPackageFormats");

        Assert.NotNull(declared);
        var formats = declared!
            .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        Assert.Contains("aab", formats);
        Assert.Contains("apk", formats);
    }

    [Fact]
    public void AndroidHead_DoesNotAlsoCarryTheSingularFormatProperty()
    {
        // Singular and plural are separate properties, and the singular one names a single format. Left
        // behind alongside the plural it is at best dead and at worst the one that wins.
        Assert.Null(PropertyValue("AndroidPackageFormat"));
    }

    [Fact]
    public void AndroidHead_PutsTheLicenceAndTheNoticesIntoAssets_UnderTheNamesTheAppReads()
    {
        // The page in Settings reads the assets by these names; a name changed on one side only leaves the
        // package carrying the files and the page saying they are missing. MSBuild writes the link with a
        // backslash on every OS, which only Windows's Path takes for a separator.
        var assets = XDocument.Load(AndroidHeadProjectPath()).Root!
            .Elements("Target")
            .Elements("ItemGroup")
            .Elements("AndroidAsset")
            .Select(asset => Path.GetFileName(((string?)asset.Attribute("Link"))?.Replace('\\', '/')))
            .ToList();

        Assert.Contains(IPackagedFiles.License, assets);
        Assert.Contains(IPackagedFiles.ThirdPartyNotices, assets);
    }

    [Fact]
    public void AndroidHead_RemovesTheDataTransportsBackend_SoMlKitsUsageReportsStayOnThePhone()
    {
        // ML Kit's usage reports go to Google through the backend this service registers. Its library manifest
        // adds the service back at every build, so only the head's removal keeps it out: dropped from the head,
        // nothing fails until the phone is caught posting to firebaselogging.googleapis.com.
        XNamespace android = "http://schemas.android.com/apk/res/android";
        XNamespace tools = "http://schemas.android.com/tools";
        var manifest = XDocument.Load(Path.Combine(
            RepoRoot.Path, "src", "BookDB.Mobile.Android", "Properties", "AndroidManifest.xml"));

        var service = Assert.Single(
            manifest.Root!.Elements("application").Elements("service"),
            element => (string?)element.Attribute(android + "name")
                == "com.google.android.datatransport.runtime.backends.TransportBackendDiscovery");
        Assert.Equal("remove", (string?)service.Attribute(tools + "node"));
    }

    private static string? PropertyValue(string name)
        => XDocument.Load(AndroidHeadProjectPath()).Root!
            .Elements("PropertyGroup")
            .Elements(name)
            .Select(e => e.Value)
            .FirstOrDefault();

    private static string AndroidHeadProjectPath()
    {
        var path = Path.Combine(
            RepoRoot.Path, "src", "BookDB.Mobile.Android", "BookDB.Mobile.Android.csproj");
        Assert.True(File.Exists(path), $"Android head project not found at: {path}");
        return path;
    }
}
