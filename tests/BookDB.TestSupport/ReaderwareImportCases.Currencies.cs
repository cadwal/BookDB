using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using BookDB.Logic.Books;
using BookDB.Logic.Import;
using BookDB.Models.Configuration;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace BookDB.TestSupport;

// The fixture's currency symbols, Readerware's one per book: three books with SEK, one with $. Book 113's prices are
// all 0.00, which Readerware writes into a price nobody entered, so only two SEK books are priced.
public abstract partial class ReaderwareImportCases
{
    private ImportService CurrencyImporter(string? region)
        => new(Factory, new ReaderwareBackupParser(), new Policy("FillMissing"), NullLogger<ImportService>.Instance,
            new DefaultCurrencyService(new Policy("FillMissing"), new OperatingSystemRegion(region)));

    [Fact]
    public async Task ThePreview_TakesSekAsWritten_AndAsksWhatTheDollarSignMeans_OnASwedishMachine()
    {
        SkipUnlessAvailable();

        var preview = await CurrencyImporter("sv-SE").PreviewAsync(FixtureFolder, await CollectionIdAsync(), Token);

        Assert.Equal([new ImportCurrencyRow("SEK", 2, "SEK"), new ImportCurrencyRow("$", 1, null)], preview.Currencies);
    }

    [Fact]
    public async Task ThePreview_TakesTheDollarSignAsTheDefaultsOwn_OnAnAustralianMachine()
    {
        SkipUnlessAvailable();

        var preview = await CurrencyImporter("en-AU").PreviewAsync(FixtureFolder, await CollectionIdAsync(), Token);

        Assert.Equal([new ImportCurrencyRow("SEK", 2, "SEK"), new ImportCurrencyRow("$", 1, "AUD")], preview.Currencies);
    }

    [Fact]
    public async Task ThePreview_ListsTheNewBooksSymbolsApart_AndOnceAllAreInTheLibraryThereAreNone()
    {
        SkipUnlessAvailable();
        var importer = CurrencyImporter("en-AU");
        var collectionId = await CollectionIdAsync();

        var first = await importer.PreviewAsync(FixtureFolder, collectionId, Token);
        await importer.ImportAsync(FixtureFolder, collectionId, cancellationToken: Token);
        var second = await importer.PreviewAsync(FixtureFolder, collectionId, Token);

        Assert.Equal(first.Currencies, first.NewBookCurrencies);
        Assert.Equal(first.Currencies, second.Currencies);
        Assert.Empty(second.NewBookCurrencies!);
    }

    [Fact]
    public async Task TheAnsweredCurrencies_ComeAcrossBesideEveryPrice()
    {
        SkipUnlessAvailable();
        var answers = new Dictionary<string, string> { ["$"] = "AUD", ["SEK"] = "SEK" };

        await CurrencyImporter("sv-SE").ImportAsync(FixtureFolder, await CollectionIdAsync(), currencyBySymbol: answers, cancellationToken: Token);

        var books = await PricedBooksAsync();
        var dollarBook = Assert.Single(books, book => book.ListPrice == 60.75m);
        Assert.Equal(((string?)null, "AUD", (string?)null), (dollarBook.PurchaseCurrency, dollarBook.ListPriceCurrency, dollarBook.SalePriceCurrency));
        var soldBook = Assert.Single(books, book => book.SalePrice == 120m);
        Assert.Equal((1m, 11m), (soldBook.PurchasePrice, soldBook.ListPrice));
        Assert.Equal(("SEK", "SEK", "SEK"), (soldBook.PurchaseCurrency, soldBook.ListPriceCurrency, soldBook.SalePriceCurrency));
    }

    [Fact]
    public async Task ASymbolLeftUnanswered_LeavesItsPricesWithoutACurrency_AndKeepsTheAmounts()
    {
        SkipUnlessAvailable();

        await CurrencyImporter("sv-SE").ImportAsync(FixtureFolder, await CollectionIdAsync(), cancellationToken: Token);

        var dollarBook = Assert.Single(await PricedBooksAsync(), book => book.ListPrice == 60.75m);
        Assert.Null(dollarBook.ListPriceCurrency);
        Assert.Null(dollarBook.PurchaseCurrency);
    }

    [Fact]
    public async Task AZeroPurchaseOrListPrice_ComesAcrossAsNoPrice_WithNoCurrency()
    {
        SkipUnlessAvailable();
        var answers = new Dictionary<string, string> { ["$"] = "AUD", ["SEK"] = "SEK" };

        await CurrencyImporter("sv-SE").ImportAsync(FixtureFolder, await CollectionIdAsync(), currencyBySymbol: answers, cancellationToken: Token);

        await using var db = await Factory.CreateDbContextAsync(Token);
        var books = await db.Books.AsNoTracking().ToListAsync(Token);
        Assert.DoesNotContain(books, book => book.PurchasePrice == 0m || book.ListPrice == 0m);
        Assert.DoesNotContain(books, book => book.PurchasePrice is null && book.PurchaseCurrency is not null);
        Assert.DoesNotContain(books, book => book.ListPrice is null && book.ListPriceCurrency is not null);
        var dollarBook = Assert.Single(books, book => book.ListPrice == 60.75m);
        Assert.Null(dollarBook.PurchasePrice);
        Assert.Equal(2, books.Count(book => book.ListPriceCurrency == "SEK"));
    }

    // Read whole and compared here: SQLite keeps a decimal as text, so an equality in the query is not one
    private async Task<List<Models.Entities.Book>> PricedBooksAsync()
    {
        await using var db = await Factory.CreateDbContextAsync(Token);
        return (await db.Books.AsNoTracking().ToListAsync(Token)).Where(book => book.ListPrice is not null).ToList();
    }
}
