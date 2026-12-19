using System.IO;
using System.Linq;
using System.Xml.Linq;
using BookDB.TestSupport;
using Xunit;

namespace BookDB.Desktop.Tests;

/// <summary>
/// The Store lists a package in the languages its manifest declares, and Windows may offer a packaged app only
/// those, so a language BookDB is translated to and the manifest leaves out could start in English.
/// </summary>
public sealed class StorePackageLanguagesTests
{
    private static readonly XNamespace Foundation = "http://schemas.microsoft.com/appx/manifest/foundation/windows10";

    [Fact]
    public void TheManifestDeclaresEveryTranslation_EnglishFirstAsTheDefault()
    {
        var translations = Directory
            .EnumerateFiles(Path.Combine(RepoRoot.Path, "src", "BookDB.Desktop", "Localization"), "Resources.*.resx")
            .Select(path => Path.GetFileNameWithoutExtension(path)["Resources.".Length..])
            .ToList();
        Assert.NotEmpty(translations);

        var template = Path.Combine(RepoRoot.Path, "packaging", "msix", "AppxManifest.xml.template");
        var declared = XDocument.Load(template).Descendants(Foundation + "Resource")
            .Select(resource => (string)resource.Attribute("Language")!)
            .ToList();

        Assert.Equal("en-us", declared[0]);
        Assert.Equal(translations.Order(), declared.Skip(1).Order());
    }
}
