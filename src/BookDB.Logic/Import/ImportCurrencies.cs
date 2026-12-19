using System;
using System.Collections.Generic;
using System.Linq;
using BookDB.Logic.Books;

namespace BookDB.Logic.Import;

/// <summary>
/// One currency symbol the backup's priced books carry, how many books carry it, and the ISO 4217 code it is
/// taken to mean: null until the user says. <see cref="Symbol"/> is empty for books with a price and no symbol.
/// </summary>
public sealed record ImportCurrencyRow(string Symbol, int BookCount, string? Code);

/// <summary>
/// Readerware writes one symbol per book, the machine's currency symbol, never a code. A symbol is taken to mean a
/// currency only when it is a code itself or it is the library's default currency's own symbol; anything else is
/// the user's to answer, because one symbol stands for many currencies (<c>$</c> for over twenty).
/// </summary>
public static class ImportCurrencies
{
    /// <summary>The symbols the priced books carry, most books first, each resolved where it can be.</summary>
    public static IReadOnlyList<ImportCurrencyRow> Rows(IEnumerable<ParsedBook> books, string? defaultCode)
        => [.. books
            .Where(HasPrice)
            .GroupBy(book => book.CurrencySymbol ?? string.Empty, StringComparer.Ordinal)
            .Select(group => new ImportCurrencyRow(group.Key, group.Count(), Resolve(group.Key, defaultCode)))
            .OrderByDescending(row => row.BookCount)
            .ThenBy(row => row.Symbol, StringComparer.Ordinal)];

    /// <summary>The code a symbol is taken to mean without asking, or null when the user must say.</summary>
    public static string? Resolve(string symbol, string? defaultCode)
    {
        var upper = symbol.ToUpperInvariant();
        if (CurrencyCatalogue.IsCode(upper)) return upper;
        if (symbol.Length > 0 && CurrencyCatalogue.Find(defaultCode) is { } currency
            && currency.Symbols.Contains(symbol, StringComparer.Ordinal))
            return currency.Code;
        return null;
    }

    /// <summary>The answers as the import reads them: each resolved row's symbol and code.</summary>
    public static IReadOnlyDictionary<string, string> Answers(IEnumerable<ImportCurrencyRow> rows)
        => rows.Where(row => row.Code is not null).ToDictionary(row => row.Symbol, row => row.Code!, StringComparer.Ordinal);

    /// <summary>
    /// Sets each price's currency from <paramref name="codeBySymbol"/>: a price whose symbol has no answer, and a
    /// missing price, get none. Every code given must be one the catalogue holds.
    /// </summary>
    public static void Apply(IEnumerable<ParsedBook> books, IReadOnlyDictionary<string, string> codeBySymbol)
    {
        foreach (var code in codeBySymbol.Values)
        {
            if (!CurrencyCatalogue.IsCode(code))
                throw new ArgumentException($"'{code}' is not an ISO 4217 code the catalogue holds.", nameof(codeBySymbol));
        }

        foreach (var book in books)
        {
            var code = codeBySymbol.GetValueOrDefault(book.CurrencySymbol ?? string.Empty);
            book.PurchaseCurrency = book.PurchasePrice is null ? null : code;
            book.ListPriceCurrency = book.ListPrice is null ? null : code;
            book.SalePriceCurrency = book.SalePrice is null ? null : code;
        }
    }

    private static bool HasPrice(ParsedBook book)
        => book.PurchasePrice is not null || book.ListPrice is not null || book.SalePrice is not null;
}
