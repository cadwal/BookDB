using BookDB.Desktop.Books;
using Xunit;

namespace BookDB.Desktop.Tests.Books;

public sealed class PriceDisplayTests
{
    [Theory]
    [InlineData("12.5", "SEK", "12.50")]
    [InlineData("12.5", null, "12.50")]
    [InlineData("0.0", "SEK", "0.00")]
    [InlineData("1200", "JPY", "1200")]
    [InlineData("1200.00", "JPY", "1200")]
    [InlineData("1.5", "BHD", "1.500")]
    [InlineData("12.500", "EUR", "12.50")]
    public void AnAmount_TakesItsCurrencysDecimals(string stored, string? code, string shown)
    {
        var amount = decimal.Parse(stored, System.Globalization.CultureInfo.InvariantCulture);

        var result = PriceDisplay.WithDecimalsOf(amount, code);

        Assert.Equal(amount, result);
        Assert.Equal(shown, result!.Value.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    [Theory]
    [InlineData("12.555", "SEK", "12.555")]
    [InlineData("1200.5", "JPY", "1200.5")]
    public void DecimalsBeyondTheCurrencys_AreKept_NotRounded(string stored, string code, string shown)
    {
        var amount = decimal.Parse(stored, System.Globalization.CultureInfo.InvariantCulture);

        Assert.Equal(shown, PriceDisplay.WithDecimalsOf(amount, code)!.Value.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    [Fact]
    public void NoAmount_IsNoAmount() => Assert.Null(PriceDisplay.WithDecimalsOf(null, "SEK"));
}
