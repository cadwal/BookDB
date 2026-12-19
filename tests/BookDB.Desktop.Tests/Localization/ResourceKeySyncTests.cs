using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using BookDB.TestSupport;
using Xunit;

namespace BookDB.Desktop.Tests.Localization;

/// <summary>
/// Every locale resx must carry the same key set as the neutral (English) file: a key added without its
/// translations silently falls back to English for those users, and a key removed from neutral but left in a
/// locale is orphaned dead weight. Locale-invariant values (glyphs) may live in neutral only, listed below.
/// </summary>
public class ResourceKeySyncTests
{
    /// <summary>Values identical in every language; the neutral entry serves all locales via fallback.</summary>
    private static readonly HashSet<string> NeutralOnlyKeys = ["BookList_Thumbnail_Badge_Text"];

    [Theory]
    [InlineData("de")]
    [InlineData("es")]
    [InlineData("fr")]
    [InlineData("it")]
    [InlineData("nl")]
    [InlineData("pt-BR")]
    [InlineData("pt-PT")]
    [InlineData("sv")]
    public void LocaleResx_CarriesTheNeutralKeySet(string locale)
    {
        var neutral = ReadKeys(ResxPath(null));
        var localized = ReadKeys(ResxPath(locale));

        var missing = neutral.Except(localized).Except(NeutralOnlyKeys).OrderBy(k => k).ToList();
        var orphaned = localized.Except(neutral).OrderBy(k => k).ToList();

        Assert.True(missing.Count == 0,
            $"Resources.{locale}.resx is missing translations for: {string.Join(", ", missing)}");
        Assert.True(orphaned.Count == 0,
            $"Resources.{locale}.resx has keys absent from the neutral file: {string.Join(", ", orphaned)}");
    }

    /// <summary>Resources.Designer.cs is maintained by hand, and each getter falls back to the English text, so a text
    /// changed in the resx alone leaves an older one behind in the code.</summary>
    [Fact]
    public void DesignerFallbacks_AreTheNeutralTexts()
    {
        var neutral = XDocument.Load(ResxPath(null)).Root!.Elements("data")
            .ToDictionary(data => (string)data.Attribute("name")!, data => Normalize((string)data.Element("value")!));
        var designer = File.ReadAllText(Path.ChangeExtension(ResxPath(null), ".Designer.cs"));

        var fallbacks = Regex.Matches(designer, """GetString\("([^"]+)", resourceCulture\) \?\? "((?:[^"\\]|\\.)*)";""");
        Assert.NotEmpty(fallbacks);

        var stale = fallbacks
            .Where(match => neutral.GetValueOrDefault(match.Groups[1].Value) != Normalize(Regex.Unescape(match.Groups[2].Value)))
            .Select(match => match.Groups[1].Value)
            .ToList();
        Assert.True(stale.Count == 0, $"Resources.Designer.cs falls back to an older text for: {string.Join(", ", stale)}");

        static string Normalize(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal);
    }

    private static HashSet<string> ReadKeys(string path)
    {
        Assert.True(File.Exists(path), $"resx not found at: {path}");
        return XDocument.Load(path).Root!.Elements("data")
            .Select(data => (string)data.Attribute("name")!)
            .ToHashSet();
    }

    private static string ResxPath(string? locale)
    {
        var name = locale is null ? "Resources.resx" : $"Resources.{locale}.resx";
        return Path.Combine(RepoRoot.Path, "src", "BookDB.Desktop", "Localization", name);
    }
}
