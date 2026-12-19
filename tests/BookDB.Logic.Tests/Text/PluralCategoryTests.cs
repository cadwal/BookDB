using System;
using System.Globalization;
using BookDB.Text;
using Xunit;

namespace BookDB.Logic.Tests.Text;

public class PluralCategoryTests
{
    public static TheoryData<string> ShippedLocales => new()
    {
        "en", "sv", "de", "es", "fr", "it", "nl", "pt-BR", "pt-PT",
    };

    [Theory]
    [MemberData(nameof(ShippedLocales))]
    public void One_IsTheFormOfExactlyOne_InEveryShippedLocale(string locale)
        => Assert.Equal(PluralForm.One, PluralCategory.For(new CultureInfo(locale), 1));

    [Theory]
    [MemberData(nameof(ShippedLocales))]
    public void Other_IsTheFormOfTwoAndOfLargerCounts_InEveryShippedLocale(string locale)
    {
        var culture = new CultureInfo(locale);
        foreach (var count in new long[] { 2, 3, 5, 11, 21, 100, 101, 1000, 1_000_000 })
            Assert.Equal(PluralForm.Other, PluralCategory.For(culture, count));
    }

    [Theory]
    [InlineData("fr", PluralForm.One)]
    [InlineData("pt-BR", PluralForm.One)]
    [InlineData("en", PluralForm.Other)]
    [InlineData("sv", PluralForm.Other)]
    [InlineData("de", PluralForm.Other)]
    [InlineData("es", PluralForm.Other)]
    [InlineData("it", PluralForm.Other)]
    [InlineData("nl", PluralForm.Other)]
    [InlineData("pt-PT", PluralForm.Other)]
    public void Zero_IsOneOnlyWhereTheLanguageSaysSo(string locale, PluralForm expected)
        => Assert.Equal(expected, PluralCategory.For(new CultureInfo(locale), 0));

    [Fact]
    public void BarePortuguese_FollowsTheBrazilianRule()
        => Assert.Equal(PluralForm.One, PluralCategory.For(new CultureInfo("pt"), 0));

    [Fact]
    public void OtherPortugueseRegions_FollowPortugal()
        => Assert.Equal(PluralForm.Other, PluralCategory.For(new CultureInfo("pt-AO"), 0));

    [Fact]
    public void ALanguageWithoutARule_UsesOneForExactlyOne()
    {
        var culture = CultureInfo.InvariantCulture;
        Assert.Equal(PluralForm.One, PluralCategory.For(culture, 1));
        Assert.Equal(PluralForm.Other, PluralCategory.For(culture, 0));
        Assert.Equal(PluralForm.Other, PluralCategory.For(culture, 2));
    }

    [Fact]
    public void ANegativeCount_IsJudgedByItsMagnitude()
    {
        Assert.Equal(PluralForm.One, PluralCategory.For(new CultureInfo("en"), -1));
        Assert.Equal(PluralForm.Other, PluralCategory.For(new CultureInfo("en"), long.MinValue));
    }

    [Fact]
    public void ANullCulture_Throws()
        => Assert.Throws<ArgumentNullException>(() => PluralCategory.For(null!, 1));
}
