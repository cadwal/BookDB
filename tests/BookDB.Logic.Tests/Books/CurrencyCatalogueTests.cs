using System.Linq;
using BookDB.Logic.Books;
using Xunit;

namespace BookDB.Logic.Tests.Books;

public sealed class CurrencyCatalogueTests
{
    [Theory]
    [InlineData("AUD")]
    [InlineData("SEK")]
    [InlineData("USD")]
    [InlineData("EUR")]
    [InlineData("GBP")]
    [InlineData("JPY")]
    public void HoldsTheCurrenciesALibraryIsLikelyToUse(string code)
    {
        Assert.True(CurrencyCatalogue.IsCode(code));
        Assert.Equal(code, CurrencyCatalogue.Find(code)!.Code);
    }

    [Theory]
    [InlineData("sek")]
    [InlineData("$")]
    [InlineData("XYZ")]
    [InlineData("")]
    [InlineData(null)]
    public void RefusesWhatIsNotACodeInCapitals(string? text)
    {
        Assert.False(CurrencyCatalogue.IsCode(text));
        Assert.Null(CurrencyCatalogue.Find(text));
    }

    [Fact]
    public void EveryEntryIsThreeCapitalLetters_WithASymbol_InCodeOrder()
    {
        var all = CurrencyCatalogue.All;

        Assert.True(all.Count > 100, $"only {all.Count} currencies");
        Assert.All(all, entry =>
        {
            Assert.Matches("^[A-Z]{3}$", entry.Code);
            Assert.NotEmpty(entry.Symbols);
        });
        Assert.Equal(all.Select(entry => entry.Code).Order(System.StringComparer.Ordinal), all.Select(entry => entry.Code));
    }

    [Fact]
    public void ADollarSign_NamesSeveralCurrencies_AustraliasAndTheUnitedStatesAmongThem()
    {
        var codes = CurrencyCatalogue.Using("$").Select(entry => entry.Code).ToList();

        Assert.Contains("AUD", codes);
        Assert.Contains("USD", codes);
        Assert.Contains("CAD", codes);
    }

    [Fact]
    public void Kr_NamesTheSwedishKrona_AmongOthers()
    {
        var codes = CurrencyCatalogue.Using("kr").Select(entry => entry.Code).ToList();

        Assert.Contains("SEK", codes);
        Assert.True(codes.Count > 1, "kr is shared with the Danish and Norwegian krone");
    }

    [Theory]
    [InlineData("en-AU", "AUD")]
    [InlineData("sv-SE", "SEK")]
    [InlineData("en-US", "USD")]
    [InlineData("de-DE", "EUR")]
    public void ASpecificCulture_GivesItsRegionsCurrency(string culture, string code)
        => Assert.Equal(code, CurrencyCatalogue.CodeForCulture(culture));

    [Theory]
    [InlineData("en")]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("not-a-culture-name-xx")]
    public void ANeutralOrUnknownCulture_GivesNoCurrency(string? culture)
        => Assert.Null(CurrencyCatalogue.CodeForCulture(culture));

    [Theory]
    [InlineData("SEK", 2)]
    [InlineData("USD", 2)]
    [InlineData("EUR", 2)]
    [InlineData("JPY", 0)]
    [InlineData("BHD", 3)]
    [InlineData(null, 2)]
    [InlineData("", 2)]
    [InlineData("XYZ", 2)]
    [InlineData("¥", 2)]
    public void ACurrencysDecimals_AreItsCulturesAndTwoForNoKnownCode(string? code, int decimals)
        => Assert.Equal(decimals, CurrencyCatalogue.DecimalsOf(code));
}
