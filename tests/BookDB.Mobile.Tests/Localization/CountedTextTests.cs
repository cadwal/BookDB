using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using BookDB.Contracts;
using BookDB.Mobile.Localization;
using BookDB.Mobile.Staging;
using BookDB.Mobile.ViewModels;
using BookDB.TestSupport;
using BookDB.Text;
using Xunit;

namespace BookDB.Mobile.Tests.Localization;

/// <summary>
/// A phone string that carries a count is a <c>…_One</c> and <c>…_Other</c> pair, chosen by the language's plural
/// rule: French says "0 livre", English "0 books". Expectations come from the resources and
/// <see cref="PluralCategory"/>, never from a display string, so the tests hold in any locale the machine runs.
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

    public static TheoryData<string> LocaleNames() => new(Locales);

    [Theory]
    [MemberData(nameof(LocalesAndCounts))]
    public void TheBatchTray_CountsItsBooksAndPhotos_InTheFormTheLanguageRuleNames(string locale, int count)
    {
        var culture = CultureInfo.GetCultureInfo(locale);
        using var _ = new CultureScope(culture);

        var store = new FakeStagingStore();
        for (int i = 0; i < count; i++)
            store.Save(new StagedBook { ClientItemId = $"b{i}", Isbn = "9780441013593", Images = [] });
        store.Save(new StagedBook
        {
            ClientItemId = "photos",
            Isbn = "9780441013593",
            Images = [.. Enumerable.Range(0, count).Select(_ => new StagedImage { Type = ScanImageType.FrontCover, Jpeg = [1] })],
        });
        var tray = new BatchTrayViewModel(store, new FakeConnectionService(), new FakeNavigator(), _ => new StubPage(), () => { });

        Assert.Equal(Expected("Batch_Upload", count + 1, culture), tray.UploadLabel);
        Assert.Equal(Expected("Batch_PhotoCount", count, culture), tray.Items.Single(row => row.Item.ClientItemId == "photos").PhotoCount);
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
                .Where(key => key.EndsWith("_One", StringComparison.Ordinal) || key.EndsWith("_Other", StringComparison.Ordinal))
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

    private static string Expected(string stem, int count, CultureInfo culture)
    {
        var form = PluralCategory.For(culture, count) == PluralForm.One ? "_One" : "_Other";
        return string.Format(culture, Resources.Find(stem + form)!, count);
    }

    private static string Name(string locale) => locale.Length == 0 ? "neutral" : locale;

    private static HashSet<string> Placeholders(string value)
        => Placeholder.Matches(value).Select(match => match.Groups[1].Value).ToHashSet();

    private static Dictionary<string, string> ReadValues(string locale)
    {
        var file = locale.Length == 0 ? "Resources.resx" : $"Resources.{locale}.resx";
        var path = Path.Combine(RepoRoot.Path, "src", "BookDB.Mobile", "Localization", file);
        return XDocument.Load(path).Root!.Elements("data")
            .ToDictionary(data => (string)data.Attribute("name")!, data => (string?)data.Element("value") ?? string.Empty);
    }

    private sealed class CultureScope : IDisposable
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
