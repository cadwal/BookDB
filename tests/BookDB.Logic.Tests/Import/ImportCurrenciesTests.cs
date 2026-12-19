using System;
using System.Collections.Generic;
using BookDB.Logic.Import;
using Xunit;

namespace BookDB.Logic.Tests.Import;

public sealed class ImportCurrenciesTests
{
    [Theory]
    [InlineData("$", "AUD", "AUD")]
    [InlineData("$", "USD", "USD")]
    [InlineData("$", "SEK", null)]
    [InlineData("$", null, null)]
    [InlineData("kr", "SEK", "SEK")]
    [InlineData("kr", "EUR", null)]
    [InlineData("SEK", null, "SEK")]
    [InlineData("sek", "AUD", "SEK")]
    [InlineData("¥", "SEK", null)]
    [InlineData("Fr.", "SEK", null)]
    [InlineData("", "SEK", null)]
    public void ASymbolIsAnsweredOnlyWhenItIsACode_OrTheDefaultsOwn(string symbol, string? defaultCode, string? expected)
        => Assert.Equal(expected, ImportCurrencies.Resolve(symbol, defaultCode));

    [Fact]
    public void TheRows_CountThePricedBooksBySymbol_MostFirst_AndABookWithNoPriceIsNotCounted()
    {
        var books = new[]
        {
            Book("$", listPrice: 10m),
            Book("$", purchasePrice: 5m),
            Book(null, salePrice: 1m),
            Book("kr"),
            Book("SEK", listPrice: 0m),
        };

        var rows = ImportCurrencies.Rows(books, "SEK");

        Assert.Equal(
            [new ImportCurrencyRow("$", 2, null), new ImportCurrencyRow("", 1, null), new ImportCurrencyRow("SEK", 1, "SEK")],
            rows);
    }

    [Fact]
    public void Applying_GivesEachPriceItsSymbolsCode_AndAMissingPriceNone()
    {
        var both = Book("$", purchasePrice: 5m, listPrice: 10m);
        var listOnly = Book("$", listPrice: 10m);
        var sold = Book("kr", salePrice: 3m);
        var unanswered = Book("¥", listPrice: 7m);

        ImportCurrencies.Apply([both, listOnly, sold, unanswered], new Dictionary<string, string> { ["$"] = "AUD", ["kr"] = "NOK" });

        Assert.Equal(("AUD", "AUD", null), (both.PurchaseCurrency, both.ListPriceCurrency, both.SalePriceCurrency));
        Assert.Equal((null, "AUD"), (listOnly.PurchaseCurrency, listOnly.ListPriceCurrency));
        Assert.Equal("NOK", sold.SalePriceCurrency);
        Assert.Null(unanswered.ListPriceCurrency);
    }

    [Fact]
    public void AnAnswerThatIsNotACode_IsRefused()
        => Assert.Throws<ArgumentException>(() =>
            ImportCurrencies.Apply([Book("$", listPrice: 1m)], new Dictionary<string, string> { ["$"] = "dollars" }));

    [Fact]
    public void TheAnswers_AreTheResolvedRows()
        => Assert.Equal(
            new Dictionary<string, string> { ["SEK"] = "SEK" },
            ImportCurrencies.Answers([new ImportCurrencyRow("SEK", 3, "SEK"), new ImportCurrencyRow("$", 1, null)]));

    private static ParsedBook Book(string? symbol, decimal? purchasePrice = null, decimal? listPrice = null, decimal? salePrice = null)
        => new() { Title = "A Book", CurrencySymbol = symbol, PurchasePrice = purchasePrice, ListPrice = listPrice, SalePrice = salePrice };
}
