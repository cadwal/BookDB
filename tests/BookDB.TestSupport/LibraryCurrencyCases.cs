using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using BookDB.Data.DbContexts;
using BookDB.Logic.Library;
using BookDB.Models.Entities;
using BookDB.Models.Results;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BookDB.TestSupport;

/// <summary>
/// The library's currencies as Maintenance lists and changes them, cases every engine's class inherits: each value
/// counted once per book across the three price currencies, a relabel that changes exactly the chosen value, and the
/// zero prices cleared with their currencies while a sale for nothing and every other price are kept.
/// </summary>
public abstract class LibraryCurrencyCases : IAsyncLifetime
{
    private ServiceProvider? _services;

    /// <summary>Why the engine cannot run here, or null when it can.</summary>
    protected virtual string? SkipReason => null;

    /// <summary>A new, migrated, empty library on the engine.</summary>
    protected abstract Task<ServiceProvider> CreateLibraryAsync(CancellationToken cancellationToken);

    protected static CancellationToken Token => TestContext.Current.CancellationToken;

    protected IDbContextFactory<BookDbContext> Factory => _services!.GetRequiredService<IDbContextFactory<BookDbContext>>();

    private LibraryCurrencies Currencies => new(Factory);

    public async ValueTask InitializeAsync()
    {
        if (SkipReason is null)
            _services = await CreateLibraryAsync(Token);
    }

    public virtual async ValueTask DisposeAsync()
    {
        if (_services is not null)
            await _services.DisposeAsync();
    }

    private void SkipUnlessAvailable() => Assert.SkipWhen(SkipReason is not null, SkipReason ?? string.Empty);

    [Fact]
    public async Task EachValue_IsCountedOncePerBook_AcrossTheThreePrices_AndASymbolIsMarked()
    {
        SkipUnlessAvailable();
        await AddAsync(
            new Book { Title = "Both", PurchasePrice = 1m, PurchaseCurrency = "SEK", ListPrice = 2m, ListPriceCurrency = "SEK" },
            new Book { Title = "Sold", ListPrice = 2m, ListPriceCurrency = "SEK", SalePrice = 3m, SalePriceCurrency = "USD" },
            new Book { Title = "Symbol", PurchasePrice = 4m, PurchaseCurrency = "$" },
            new Book { Title = "Unpriced" });

        var currencies = await Currencies.ListAsync(Token);

        Assert.Equal(
            [new LibraryCurrency("SEK", 2, true), new LibraryCurrency("$", 1, false), new LibraryCurrency("USD", 1, true)],
            currencies);
    }

    [Fact]
    public async Task ARelabel_ChangesTheChosenValueInEveryColumn_AndNothingElse()
    {
        SkipUnlessAvailable();
        var dollars = new Book
        {
            Title = "Dollars", PurchasePrice = 1m, PurchaseCurrency = "$", ListPrice = 2m, ListPriceCurrency = "$",
            SalePrice = 3m, SalePriceCurrency = "$",
        };
        var mixed = new Book { Title = "Mixed", PurchasePrice = 4m, PurchaseCurrency = "SEK", ListPrice = 5m, ListPriceCurrency = "$" };
        var lowerCase = new Book { Title = "Lower case", PurchasePrice = 6m, PurchaseCurrency = "sek" };
        await AddAsync(dollars, mixed, lowerCase);

        var books = await Currencies.RelabelAsync("SEK", "NOK", Token);
        var dollarBooks = await Currencies.RelabelAsync("$", "AUD", Token);

        Assert.Equal((1, 2), (books, dollarBooks));
        var stored = await StoredAsync();
        Assert.Equal(("AUD", "AUD", "AUD"), Currency(stored[dollars.BookId]));
        Assert.Equal(("NOK", "AUD", null), Currency(stored[mixed.BookId]));
        Assert.Equal(("sek", null, null), Currency(stored[lowerCase.BookId]));
        Assert.Equal((1m, 2m, 3m), (stored[dollars.BookId].PurchasePrice, stored[dollars.BookId].ListPrice, stored[dollars.BookId].SalePrice));
    }

    [Fact]
    public async Task ARelabelToAValueThatIsNotACode_IsRefused_AndChangesNothing()
    {
        SkipUnlessAvailable();
        var book = new Book { Title = "Priced", PurchasePrice = 1m, PurchaseCurrency = "$" };
        await AddAsync(book);

        await Assert.ThrowsAsync<ArgumentException>(() => Currencies.RelabelAsync("$", "XYZ", Token));

        Assert.Equal("$", (await StoredAsync())[book.BookId].PurchaseCurrency);
    }

    [Fact]
    public async Task TheZeroPrices_AreCountedPerBook_AndClearedWithTheirCurrencies_KeepingASaleForNothing()
    {
        SkipUnlessAvailable();
        var zeros = new Book
        {
            Title = "Zeros", PurchasePrice = 0m, PurchaseCurrency = "USD", ListPrice = 0m, ListPriceCurrency = "USD",
            SalePrice = 0m, SalePriceCurrency = "USD",
        };
        var givenAway = new Book
        {
            Title = "Given away", ListPrice = 0m, ListPriceCurrency = "SEK", SalePrice = 0m, SalePriceCurrency = "SEK",
            SaleDate = new DateTime(2026, 3, 4),
        };
        var priced = new Book
        {
            Title = "Priced", PurchasePrice = 0.01m, PurchaseCurrency = "SEK", ListPrice = 12m, ListPriceCurrency = "SEK",
            SalePrice = 5m, SalePriceCurrency = "SEK",
        };
        await AddAsync(zeros, givenAway, priced);

        Assert.Equal(2, await Currencies.CountZeroPricesAsync(Token));
        Assert.Equal(2, await Currencies.ClearZeroPricesAsync(Token));

        var stored = await StoredAsync();
        Assert.Equal((null, null, null), Prices(stored[zeros.BookId]));
        Assert.Equal((null, null, null), Currency(stored[zeros.BookId]));
        Assert.Equal((null, null, 0m), Prices(stored[givenAway.BookId]));
        Assert.Equal((null, null, "SEK"), Currency(stored[givenAway.BookId]));
        Assert.Equal((0.01m, 12m, 5m), Prices(stored[priced.BookId]));
        Assert.Equal(("SEK", "SEK", "SEK"), Currency(stored[priced.BookId]));
        Assert.Equal(0, await Currencies.CountZeroPricesAsync(Token));
    }

    [Fact]
    public async Task AZeroItemValueAmazonPriceOrSalesRank_IsCountedAndCleared_KeepingADatedValuationAndAZeroCount()
    {
        SkipUnlessAvailable();
        var valued = new DateTime(2026, 3, 4);
        var zeros = new Book
        {
            Title = "Zeros", ItemValue = 0m, AmazonNewValue = 0m, AmazonUsedValue = 0m, AmazonCollectibleValue = 0m,
            AmazonNewCount = 0, AmazonUsedCount = 0, AmazonCollectibleCount = 0, SalesRank = 0,
        };
        var valuedAtNothing = new Book { Title = "Valued at nothing", ItemValue = 0m, ValuationDate = valued };
        var rankOnly = new Book { Title = "Rank only", SalesRank = 0, AmazonUsedValue = 3m };
        var filled = new Book
        {
            Title = "Filled", ItemValue = 0.01m, AmazonNewValue = 1m, AmazonUsedValue = 2m, AmazonCollectibleValue = 3m, SalesRank = 4,
        };
        var countsOnly = new Book { Title = "Counts only", AmazonNewCount = 0, AmazonUsedCount = 0, AmazonCollectibleCount = 0 };
        await AddAsync(zeros, valuedAtNothing, rankOnly, filled, countsOnly);

        Assert.Equal(2, await Currencies.CountZeroPricesAsync(Token));
        Assert.Equal(2, await Currencies.ClearZeroPricesAsync(Token));

        var stored = await StoredAsync();
        Assert.Equal((null, null, null, null, null), Values(stored[zeros.BookId]));
        Assert.Equal((0, 0, 0), Counts(stored[zeros.BookId]));
        Assert.Equal((0m, null, null, null, null), Values(stored[valuedAtNothing.BookId]));
        Assert.Equal(valued, stored[valuedAtNothing.BookId].ValuationDate);
        Assert.Equal((null, null, 3m, null, null), Values(stored[rankOnly.BookId]));
        Assert.Equal((0.01m, 1m, 2m, 3m, 4), Values(stored[filled.BookId]));
        Assert.Equal((0, 0, 0), Counts(stored[countsOnly.BookId]));
        Assert.Equal(0, await Currencies.CountZeroPricesAsync(Token));
    }

    private async Task AddAsync(params Book[] books)
    {
        await using var db = await Factory.CreateDbContextAsync(Token);
        db.Books.AddRange(books);
        await db.SaveChangesAsync(Token);
    }

    private async Task<System.Collections.Generic.Dictionary<int, Book>> StoredAsync()
    {
        await using var db = await Factory.CreateDbContextAsync(Token);
        return await db.Books.AsNoTracking().ToDictionaryAsync(book => book.BookId, Token);
    }

    private static (string?, string?, string?) Currency(Book book)
        => (book.PurchaseCurrency, book.ListPriceCurrency, book.SalePriceCurrency);

    private static (decimal?, decimal?, decimal?, decimal?, int?) Values(Book book)
        => (book.ItemValue, book.AmazonNewValue, book.AmazonUsedValue, book.AmazonCollectibleValue, book.SalesRank);

    private static (int?, int?, int?) Counts(Book book)
        => (book.AmazonNewCount, book.AmazonUsedCount, book.AmazonCollectibleCount);

    private static (decimal?, decimal?, decimal?) Prices(Book book) => (book.PurchasePrice, book.ListPrice, book.SalePrice);
}
