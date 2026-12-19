using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using BookDB.Desktop.Localization;
using BookDB.Desktop.Shell;
using BookDB.TestSupport;
using BookDB.Text;
using Xunit;

namespace BookDB.Desktop.Tests.Localization;

/// <summary>
/// A message that carries a count is a <c>…_One</c> and <c>…_Other</c> pair, chosen by the language's plural rule.
/// Expectations come from the resources and <see cref="PluralCategory"/>, never from a display string, so the
/// tests hold in any locale the machine runs.
/// </summary>
public class CountedTextTests
{
    private static readonly string[] Locales = ["", "sv", "de", "es", "fr", "it", "nl", "pt-BR", "pt-PT"];

    private static readonly Regex Placeholder = new(@"\{(\d+)[^}]*\}", RegexOptions.Compiled);

    public static TheoryData<string, int> LocalesAndCounts()
    {
        var data = new TheoryData<string, int>();
        foreach (var locale in Locales)
            foreach (var count in new[] { 0, 1, 2 })
                data.Add(locale, count);
        return data;
    }

    [Theory]
    [MemberData(nameof(LocalesAndCounts))]
    public void TheStatusBarBookCount_TakesTheFormTheLanguageRuleNames(string locale, int count)
    {
        var culture = CultureInfo.GetCultureInfo(locale);
        using var _ = new CultureScope(culture);

        var form = PluralCategory.For(culture, count) == PluralForm.One ? "_One" : "_Other";
        var all = Resources.ResourceManager.GetString("StatusBar_BookCount_All" + form, culture)!;
        var filtered = Resources.ResourceManager.GetString("StatusBar_BookCount_Filtered" + form, culture)!;

        Assert.Equal(
            count == 0 ? string.Empty : string.Format(culture, all, count),
            MainWindowViewModel.ComposeBookCountText(count, count));
        Assert.Equal(
            string.Format(culture, filtered, count, 5),
            MainWindowViewModel.ComposeBookCountText(count, 5));
    }

    [Theory]
    [MemberData(nameof(LocaleNames))]
    public void TheStatusBarBookCount_IsWordedDifferentlyForOneAndOther(string locale)
    {
        var culture = CultureInfo.GetCultureInfo(locale);

        Assert.NotEqual(
            Resources.ResourceManager.GetString("StatusBar_BookCount_All_One", culture),
            Resources.ResourceManager.GetString("StatusBar_BookCount_All_Other", culture));
        Assert.NotEqual(
            Resources.ResourceManager.GetString("StatusBar_BookCount_Filtered_One", culture),
            Resources.ResourceManager.GetString("StatusBar_BookCount_Filtered_Other", culture));
    }

    [Theory]
    [MemberData(nameof(LocaleNames))]
    public void CountedText_PicksByTheResourceLanguagesRule(string locale)
    {
        var culture = CultureInfo.GetCultureInfo(locale);
        using var _ = new CultureScope(culture);

        foreach (var count in new long[] { 0, 1, 2, 21 })
        {
            var expected = PluralCategory.For(culture, count) == PluralForm.One ? "one" : "other";
            Assert.Equal(expected, CountedText.Pick(count, "one", "other"));
        }
    }

    [Fact]
    public void EveryCountedKey_HasBothForms_WithTheSamePlaceholders_InEveryLocale()
    {
        var problems = new List<string>();
        foreach (var locale in Locales)
        {
            var values = ReadValues(locale);
            var counted = values.Keys
                .Where(key => key.EndsWith("_One", System.StringComparison.Ordinal)
                    || key.EndsWith("_Other", System.StringComparison.Ordinal))
                .Select(key => key[..key.LastIndexOf('_')])
                .Distinct();

            foreach (var stem in counted)
            {
                if (!values.TryGetValue(stem + "_One", out var one) || !values.TryGetValue(stem + "_Other", out var other))
                {
                    problems.Add($"{Name(locale)}: {stem} lacks a form");
                    continue;
                }

                if (!Placeholders(one).SetEquals(Placeholders(other)))
                    problems.Add($"{Name(locale)}: {stem}'s forms carry different placeholders");
            }
        }

        Assert.True(problems.Count == 0, string.Join("; ", problems));
    }

    public static TheoryData<string> LocaleNames() => new(Locales);

    private static string Name(string locale) => locale.Length == 0 ? "neutral" : locale;

    private static HashSet<string> Placeholders(string value)
        => Placeholder.Matches(value).Select(match => match.Groups[1].Value).ToHashSet();

    private static Dictionary<string, string> ReadValues(string locale)
    {
        var file = locale.Length == 0 ? "Resources.resx" : $"Resources.{locale}.resx";
        var path = Path.Combine(RepoRoot.Path, "src", "BookDB.Desktop", "Localization", file);
        return XDocument.Load(path).Root!.Elements("data")
            .ToDictionary(data => (string)data.Attribute("name")!, data => (string?)data.Element("value") ?? string.Empty);
    }

    private sealed class CultureScope : System.IDisposable
    {
        private readonly CultureInfo _culture = CultureInfo.CurrentCulture;
        private readonly CultureInfo _uiCulture = CultureInfo.CurrentUICulture;

        public CultureScope(CultureInfo culture)
        {
            CultureInfo.CurrentCulture = culture;
            CultureInfo.CurrentUICulture = culture;
        }

        public void Dispose()
        {
            CultureInfo.CurrentCulture = _culture;
            CultureInfo.CurrentUICulture = _uiCulture;
        }
    }
}
