using System.Linq;
using BookDB.Desktop.Books;
using BookDB.Desktop.Localization;
using Xunit;

namespace BookDB.Desktop.Tests.Books;

public sealed class CurrencyFieldTests
{
    [Fact]
    public void TypedText_IsUpperCasedAndTrimmed()
    {
        var field = new CurrencyField { Text = " sek" };

        Assert.Equal("SEK", field.Text);
        Assert.Equal("SEK", field.Code);
        Assert.True(field.IsValid);
        Assert.False(field.HasErrors);
    }

    [Fact]
    public void AnEmptyBox_IsValid_AndStoresNothing()
    {
        var field = new CurrencyField();
        field.Load(null);

        Assert.True(field.IsValid);
        Assert.Null(field.Code);
        Assert.False(field.IsFlagged);
    }

    [Fact]
    public void ThreeLettersNotInTheCatalogue_AreAnErrorAtOnce()
    {
        var field = new CurrencyField { Text = "XYZ" };

        Assert.False(field.IsValid);
        Assert.True(field.HasErrors);
        Assert.Equal([Resources.CurrencyBox_NotACode], field.GetErrors(nameof(CurrencyField.Text)).Cast<string>());
        Assert.Equal(Resources.CurrencyBox_NotACode, field.Notice);
    }

    [Fact]
    public void AnIncompleteCode_IsInvalid_ButShownAsAnErrorOnlyOnceTheBoxIsLeft()
    {
        var field = new CurrencyField { Text = "SE" };
        Assert.False(field.IsValid);
        Assert.False(field.HasErrors);

        field.Leave();
        Assert.True(field.HasErrors);

        field.Text = "SEK";
        Assert.False(field.HasErrors);
        field.Text = "S";
        Assert.False(field.HasErrors);
    }

    [Fact]
    public void AStoredValueThatIsNotACode_IsKeptAsWritten_AndFlagged()
    {
        var field = new CurrencyField();
        field.Load("us$");

        Assert.Equal("us$", field.Text);
        Assert.Equal("us$", field.Code);
        Assert.True(field.IsValid);
        Assert.True(field.IsFlagged);
        Assert.False(field.HasErrors);
        Assert.Equal(Resources.CurrencyBox_StoredNotACode, field.Notice);

        field.Text = "US$";
        Assert.False(field.IsValid);
        Assert.False(field.IsFlagged);
    }

    [Fact]
    public void Load_DoesNotCountAsTyping()
    {
        var field = new CurrencyField { Text = "SE" };
        field.Leave();

        field.Load("EUR");

        Assert.Equal("EUR", field.Text);
        Assert.False(field.HasErrors);
        Assert.False(field.IsFlagged);
    }

    [Fact]
    public void TheCodesListedFirst_LeadTheList_AndEveryCodeIsListedOnce()
    {
        var field = new CurrencyField(["USD", "AUD", "NOTACODE"]);
        Assert.Equal(["USD", "AUD"], field.Options.Take(2).Select(option => option.Code));

        field.ListFirst(["SEK"]);
        Assert.Equal("SEK", field.Options[0].Code);
        Assert.Equal(field.Options.Count, field.Options.Select(option => option.Code).Distinct().Count());
        Assert.Contains("kr", field.Options[0].SymbolsText);
    }
}
