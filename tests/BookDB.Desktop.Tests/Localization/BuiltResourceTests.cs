using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using BookDB.Desktop.Localization;
using Xunit;

namespace BookDB.Desktop.Tests.Localization;

/// <summary>
/// Reads the resources as built, not the resx text: an entry inside an XML comment is in the file but in no
/// assembly, and the hand-maintained <see cref="Resources"/> getters fall back to English, so nothing on
/// screen says a string is missing.
/// </summary>
public class BuiltResourceTests
{
    /// <summary>Values identical in every language; the neutral entry serves all locales via fallback.</summary>
    private static readonly HashSet<string> NeutralOnlyKeys = ["BookList_Thumbnail_Badge_Text"];

    [Fact]
    public void EveryResourcesProperty_IsInTheBuiltNeutralResources()
    {
        var neutral = BuiltKeys(CultureInfo.InvariantCulture);

        var missing = typeof(Resources)
            .GetProperties(BindingFlags.Public | BindingFlags.Static)
            .Where(property => property.PropertyType == typeof(string))
            .Select(property => property.Name)
            .Where(name => !neutral.Contains(name))
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToList();

        Assert.True(missing.Count == 0,
            "These Resources properties have no entry in the built neutral resources: " + string.Join(", ", missing));
    }

    [Theory]
    [InlineData("de")]
    [InlineData("es")]
    [InlineData("fr")]
    [InlineData("it")]
    [InlineData("nl")]
    [InlineData("pt-BR")]
    [InlineData("pt-PT")]
    [InlineData("sv")]
    public void EveryLocale_BuildsTheNeutralKeySet(string locale)
    {
        var neutral = BuiltKeys(CultureInfo.InvariantCulture);
        var localized = BuiltKeys(CultureInfo.GetCultureInfo(locale));

        var missing = neutral.Except(localized).Except(NeutralOnlyKeys).OrderBy(key => key, StringComparer.Ordinal).ToList();

        Assert.True(missing.Count == 0,
            $"The built {locale} resources lack: {string.Join(", ", missing)}");
    }

    private static HashSet<string> BuiltKeys(CultureInfo culture)
    {
        var set = Resources.ResourceManager.GetResourceSet(culture, createIfNotExists: true, tryParents: false);
        Assert.NotNull(set);
        return set.Cast<DictionaryEntry>().Select(entry => (string)entry.Key).ToHashSet(StringComparer.Ordinal);
    }
}
