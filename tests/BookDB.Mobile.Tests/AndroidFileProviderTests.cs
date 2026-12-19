using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using BookDB.Mobile.Diagnostics;
using BookDB.TestSupport;
using Xunit;

namespace BookDB.Mobile.Tests;

/// <summary>
/// The share sheet reaches the log only through the head's FileProvider, and three files must agree for it
/// to: the authority the sharer asks for, the one the manifest declares, and a path the provider exposes that
/// is the folder the log is written to. A mismatch shows only on the phone, as a crash on <em>Share log</em>,
/// and the head is not built by this suite (see <see cref="AndroidHeadTests"/>).
/// </summary>
public sealed class AndroidFileProviderTests
{
    private static readonly XNamespace AndroidNamespace = "http://schemas.android.com/apk/res/android";

    private static string Head(params string[] parts) =>
        Path.Combine([RepoRoot.Path, "src", "BookDB.Mobile.Android", .. parts]);

    private static XElement Provider() => XDocument.Load(Head("Properties", "AndroidManifest.xml")).Root!
        .Element("application")!
        .Elements("provider")
        .Single(provider => (string?)provider.Attribute(AndroidNamespace + "name") == "androidx.core.content.FileProvider");

    [Fact]
    public void TheManifestsAuthority_IsTheOneTheSharerAsksFor()
    {
        string applicationId = XDocument.Load(Head("BookDB.Mobile.Android.csproj")).Root!
            .Elements("PropertyGroup").Elements("ApplicationId").Single().Value;
        string suffix = Regex.Match(
            File.ReadAllText(Head("AndroidFileSharer.cs")),
            @"AuthoritySuffix\s*=\s*""(?<suffix>[^""]+)""").Groups["suffix"].Value;

        Assert.NotEmpty(suffix);
        Assert.Equal(applicationId + suffix, (string?)Provider().Attribute(AndroidNamespace + "authorities"));
    }

    /// <summary>Not exported, and granting per share: no other app can read the folder on its own.</summary>
    [Fact]
    public void TheProvider_IsReachedOnlyThroughAShareGrant()
    {
        var provider = Provider();

        Assert.Equal("false", (string?)provider.Attribute(AndroidNamespace + "exported"));
        Assert.Equal("true", (string?)provider.Attribute(AndroidNamespace + "grantUriPermissions"));
    }

    /// <summary>The paired identity holds the device's private key and sits beside the log in the same
    /// private folder, so the provider exposes the log's folder alone.</summary>
    [Fact]
    public void TheProvider_ExposesTheLogFolderAndNothingElse()
    {
        string resource = (string)Provider().Element("meta-data")!.Attribute(AndroidNamespace + "resource")!;
        Assert.StartsWith("@xml/", resource, StringComparison.Ordinal);
        var paths = XDocument.Load(Head("Resources", "xml", resource["@xml/".Length..] + ".xml")).Root!.Elements().ToList();

        var only = Assert.Single(paths);
        Assert.Equal("files-path", only.Name.LocalName);

        string appData = Path.Combine(TestTemp.Root, $"bookdb_provider_{Guid.NewGuid():N}");
        try
        {
            using (var diagnostics = new CompanionDiagnostics(appData, "test") { Enabled = true })
            {
                string folder = Path.GetRelativePath(appData, Path.GetDirectoryName(diagnostics.LogFiles.Single())!);
                Assert.Equal(folder + "/", (string?)only.Attribute("path"));
            }
        }
        finally
        {
            Directory.Delete(appData, recursive: true);
        }
    }
}
