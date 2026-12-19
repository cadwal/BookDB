using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using BookDB.Data.DbContexts;
using BookDB.Logic.Books;
using BookDB.Models.Entities;
using BookDB.Models.Results;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Query;

namespace BookDB.Logic.Library;

/// <summary>
/// The currencies the library's prices carry, and the two changes Maintenance makes to them: one currency relabelled
/// as another across the three price currencies, without converting any amount, and the zero prices cleared with
/// their currencies, the zero item values, Amazon prices and sales ranks among them, as Readerware wrote a zero where
/// nothing was entered. The rows are chosen in memory and updated by key, so every engine compares the same way:
/// MySQL's collation would take <c>Sek</c> for <c>SEK</c>, and SQLite keeps a decimal as text.
/// </summary>
public sealed class LibraryCurrencies
{
    private const int BooksPerUpdate = 500;

    private readonly IDbContextFactory<BookDbContext> _factory;

    public LibraryCurrencies(IDbContextFactory<BookDbContext> factory)
    {
        _factory = factory;
    }

    /// <summary>Every currency value a book's purchase, list or sale price carries, an amount entered or not, most books first.</summary>
    public async Task<IReadOnlyList<LibraryCurrency>> ListAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await _factory.CreateDbContextAsync(cancellationToken);
        var books = await CurrenciesOf(db).ToListAsync(cancellationToken);
        return [.. books
            .SelectMany(book => new[] { book.Purchase, book.List, book.Sale }
                .Where(value => !string.IsNullOrEmpty(value))
                .Distinct(StringComparer.Ordinal))
            .GroupBy(value => value!, StringComparer.Ordinal)
            .Select(group => new LibraryCurrency(group.Key, group.Count(), CurrencyCatalogue.IsCode(group.Key)))
            .OrderByDescending(currency => currency.BookCount)
            .ThenBy(currency => currency.Value, StringComparer.Ordinal)];
    }

    /// <summary>
    /// Writes <paramref name="to"/> wherever a price currency is exactly <paramref name="from"/>, in one transaction.
    /// Returns how many books changed.
    /// </summary>
    public async Task<int> RelabelAsync(string from, string to, CancellationToken cancellationToken = default)
    {
        if (!CurrencyCatalogue.IsCode(to))
            throw new ArgumentException($"'{to}' is not an ISO 4217 code the catalogue holds.", nameof(to));

        await using var db = await _factory.CreateDbContextAsync(cancellationToken);
        var strategy = db.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            var books = await CurrenciesOf(db).ToListAsync(cancellationToken);
            var purchase = books.Where(book => book.Purchase == from).Select(book => book.BookId).ToList();
            var list = books.Where(book => book.List == from).Select(book => book.BookId).ToList();
            var sale = books.Where(book => book.Sale == from).Select(book => book.BookId).ToList();

            await UpdateAsync(db, purchase, set => set.SetProperty(book => book.PurchaseCurrency, to), cancellationToken);
            await UpdateAsync(db, list, set => set.SetProperty(book => book.ListPriceCurrency, to), cancellationToken);
            await UpdateAsync(db, sale, set => set.SetProperty(book => book.SalePriceCurrency, to), cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return purchase.Concat(list).Concat(sale).Distinct().Count();
        });
    }

    /// <summary>
    /// How many books have a zero purchase or list price, item value, Amazon price or sales rank, or a zero sale price
    /// without a sale date. A zero Amazon count is an answer, none on offer, and is not counted.
    /// </summary>
    public async Task<int> CountZeroPricesAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await _factory.CreateDbContextAsync(cancellationToken);
        return ZeroPrices(await PricesOf(db).ToListAsync(cancellationToken)).Books;
    }

    /// <summary>
    /// Empties each zero <see cref="CountZeroPricesAsync"/> counts, a price with its currency, in one transaction. A
    /// zero sale price beside a sale date is a sale for nothing and is kept, and so is a zero item value beside a
    /// valuation date. Returns how many books changed.
    /// </summary>
    public async Task<int> ClearZeroPricesAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await _factory.CreateDbContextAsync(cancellationToken);
        var strategy = db.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            var zeros = ZeroPrices(await PricesOf(db).ToListAsync(cancellationToken));

            await UpdateAsync(db, zeros.Purchase, set => set
                .SetProperty(book => book.PurchasePrice, (decimal?)null)
                .SetProperty(book => book.PurchaseCurrency, (string?)null), cancellationToken);
            await UpdateAsync(db, zeros.List, set => set
                .SetProperty(book => book.ListPrice, (decimal?)null)
                .SetProperty(book => book.ListPriceCurrency, (string?)null), cancellationToken);
            await UpdateAsync(db, zeros.Sale, set => set
                .SetProperty(book => book.SalePrice, (decimal?)null)
                .SetProperty(book => book.SalePriceCurrency, (string?)null), cancellationToken);
            await UpdateAsync(db, zeros.ItemValue, set => set.SetProperty(book => book.ItemValue, (decimal?)null), cancellationToken);
            await UpdateAsync(db, zeros.AmazonNew, set => set.SetProperty(book => book.AmazonNewValue, (decimal?)null), cancellationToken);
            await UpdateAsync(db, zeros.AmazonUsed, set => set.SetProperty(book => book.AmazonUsedValue, (decimal?)null), cancellationToken);
            await UpdateAsync(db, zeros.AmazonCollectible, set => set.SetProperty(book => book.AmazonCollectibleValue, (decimal?)null), cancellationToken);
            await UpdateAsync(db, zeros.SalesRank, set => set.SetProperty(book => book.SalesRank, (int?)null), cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return zeros.Books;
        });
    }

    private static IQueryable<BookCurrencies> CurrenciesOf(BookDbContext db)
        => db.Books.AsNoTracking()
            .Where(book => book.PurchaseCurrency != null || book.ListPriceCurrency != null || book.SalePriceCurrency != null)
            .Select(book => new BookCurrencies(book.BookId, book.PurchaseCurrency, book.ListPriceCurrency, book.SalePriceCurrency));

    private static IQueryable<BookPrices> PricesOf(BookDbContext db)
        => db.Books.AsNoTracking()
            .Where(book => book.PurchasePrice != null || book.ListPrice != null || book.SalePrice != null
                || book.ItemValue != null || book.AmazonNewValue != null || book.AmazonUsedValue != null
                || book.AmazonCollectibleValue != null || book.SalesRank != null)
            .Select(book => new BookPrices(
                book.BookId, book.PurchasePrice, book.ListPrice, book.SalePrice, book.SaleDate, book.ItemValue, book.ValuationDate,
                book.AmazonNewValue, book.AmazonUsedValue, book.AmazonCollectibleValue, book.SalesRank));

    private static ZeroPriceBooks ZeroPrices(IReadOnlyList<BookPrices> books)
    {
        List<int> Having(Func<BookPrices, bool> isZero) => books.Where(isZero).Select(book => book.BookId).ToList();

        return new ZeroPriceBooks(
            Purchase: Having(book => book.Purchase == 0m),
            List: Having(book => book.List == 0m),
            Sale: Having(book => book.Sale == 0m && book.SaleDate is null),
            ItemValue: Having(book => book.ItemValue == 0m && book.ValuationDate is null),
            AmazonNew: Having(book => book.AmazonNew == 0m),
            AmazonUsed: Having(book => book.AmazonUsed == 0m),
            AmazonCollectible: Having(book => book.AmazonCollectible == 0m),
            SalesRank: Having(book => book.SalesRank == 0));
    }

    private static async Task UpdateAsync(
        BookDbContext db, List<int> bookIds, Action<UpdateSettersBuilder<Book>> set,
        CancellationToken cancellationToken)
    {
        foreach (var chunk in bookIds.Chunk(BooksPerUpdate))
            await db.Books.Where(book => chunk.Contains(book.BookId)).ExecuteUpdateAsync(set, cancellationToken);
    }

    private sealed record BookCurrencies(int BookId, string? Purchase, string? List, string? Sale);

    private sealed record BookPrices(
        int BookId, decimal? Purchase, decimal? List, decimal? Sale, DateTime? SaleDate, decimal? ItemValue, DateTime? ValuationDate,
        decimal? AmazonNew, decimal? AmazonUsed, decimal? AmazonCollectible, int? SalesRank);

    private sealed record ZeroPriceBooks(
        List<int> Purchase, List<int> List, List<int> Sale, List<int> ItemValue,
        List<int> AmazonNew, List<int> AmazonUsed, List<int> AmazonCollectible, List<int> SalesRank)
    {
        public int Books { get; } = new[] { Purchase, List, Sale, ItemValue, AmazonNew, AmazonUsed, AmazonCollectible, SalesRank }
            .SelectMany(bookIds => bookIds).Distinct().Count();
    }
}
