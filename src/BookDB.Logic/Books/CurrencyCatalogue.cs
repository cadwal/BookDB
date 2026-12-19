using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace BookDB.Logic.Books;

/// <summary>
/// One ISO 4217 currency, the symbols the cultures that use it write for it, and the number of decimals an amount in
/// it is written with.
/// </summary>
public sealed record CurrencyEntry(string Code, IReadOnlyList<string> Symbols, int Decimals);

/// <summary>
/// The ISO 4217 currencies .NET's regions know, each with its symbols. A symbol is not a currency: <c>$</c> is used
/// by over twenty of them, and a culture can write <c>¥</c> for a currency the region data gives another code, so a
/// symbol names candidates, never an answer.
/// </summary>
public static class CurrencyCatalogue
{
    private static readonly Lazy<IReadOnlyDictionary<string, CurrencyEntry>> Entries = new(Build);
    private static readonly Lazy<IReadOnlyList<CurrencyEntry>> EntriesByCode =
        new(() => [.. Entries.Value.Values.OrderBy(entry => entry.Code, StringComparer.Ordinal)]);

    /// <summary>Every currency, ordered by code.</summary>
    public static IReadOnlyList<CurrencyEntry> All => EntriesByCode.Value;

    /// <summary>True when <paramref name="code"/> is a code in the catalogue, written in capitals.</summary>
    public static bool IsCode(string? code) => code is not null && Entries.Value.ContainsKey(code);

    public static CurrencyEntry? Find(string? code)
        => code is not null && Entries.Value.TryGetValue(code, out var entry) ? entry : null;

    /// <summary>
    /// The decimals an amount in <paramref name="code"/> is written with (SEK 2, JPY 0, BHD 3), and two for no code or
    /// one the catalogue does not hold.
    /// </summary>
    public static int DecimalsOf(string? code) => Find(code)?.Decimals ?? DefaultDecimals;

    private const int DefaultDecimals = 2;

    /// <summary>The currencies whose symbols include <paramref name="symbol"/>, ordered by code.</summary>
    public static IReadOnlyList<CurrencyEntry> Using(string symbol)
        => [.. All.Where(entry => entry.Symbols.Contains(symbol, StringComparer.Ordinal))];

    /// <summary>
    /// The currency of the region a specific culture names (<c>en-AU</c> gives AUD), or null for a neutral or
    /// invariant culture, or a region whose code the catalogue does not hold.
    /// </summary>
    public static string? CodeForCulture(string? cultureName)
    {
        if (string.IsNullOrEmpty(cultureName)) return null;
        try
        {
            var culture = CultureInfo.GetCultureInfo(cultureName);
            if (culture.IsNeutralCulture) return null;
            var code = new RegionInfo(culture.Name).ISOCurrencySymbol;
            return IsCode(code) ? code : null;
        }
        catch (ArgumentException)
        {
            // CultureNotFoundException included: a name the platform does not know has no region
            return null;
        }
    }

    private static IReadOnlyDictionary<string, CurrencyEntry> Build()
    {
        var symbolsByCode = new Dictionary<string, SortedSet<string>>(StringComparer.Ordinal);
        var decimalsByCode = new Dictionary<string, Dictionary<int, int>>(StringComparer.Ordinal);
        foreach (var culture in CultureInfo.GetCultures(CultureTypes.SpecificCultures))
        {
            RegionInfo region;
            try { region = new RegionInfo(culture.Name); }
            catch (ArgumentException) { continue; }   // a specific culture with no region of its own

            var code = region.ISOCurrencySymbol;
            if (code.Length != 3 || !code.All(char.IsAsciiLetterUpper)) continue;

            if (!symbolsByCode.TryGetValue(code, out var symbols))
                symbolsByCode[code] = symbols = new SortedSet<string>(StringComparer.Ordinal);
            AddSymbol(symbols, region.CurrencySymbol);
            AddSymbol(symbols, culture.NumberFormat.CurrencySymbol);

            if (!decimalsByCode.TryGetValue(code, out var decimalsCounted))
                decimalsByCode[code] = decimalsCounted = [];
            var decimals = culture.NumberFormat.CurrencyDecimalDigits;
            decimalsCounted[decimals] = decimalsCounted.GetValueOrDefault(decimals) + 1;
        }

        return symbolsByCode.ToDictionary(
            pair => pair.Key,
            pair => new CurrencyEntry(pair.Key, [.. pair.Value], MostWritten(decimalsByCode[pair.Key])),
            StringComparer.Ordinal);
    }

    // The cultures sharing a currency agree on its decimals in .NET 10's data; should one ever differ, most cultures win
    private static int MostWritten(Dictionary<int, int> decimalsCounted)
        => decimalsCounted.OrderByDescending(pair => pair.Value).ThenBy(pair => pair.Key).First().Key;

    private static void AddSymbol(SortedSet<string> symbols, string symbol)
    {
        var trimmed = symbol.Trim();
        if (trimmed.Length > 0) symbols.Add(trimmed);
    }
}
