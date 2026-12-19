using BookDB.Logic.Books;

namespace BookDB.Desktop.Books;

/// <summary>
/// The amount a price box shows: the stored amount written with its currency's decimals (SQLite keeps 12.50 as
/// <c>12.5</c>). Only the decimal's scale changes, never its value, so an amount with more decimals than its currency
/// uses keeps them rather than being rounded for display.
/// </summary>
public static class PriceDisplay
{
    // Dividing by one with 28 decimals leaves the quotient at the smallest scale that holds it
    private const decimal OneWithMostDecimals = 1.0000000000000000000000000000m;

    public static decimal? WithDecimalsOf(decimal? amount, string? currencyCode)
    {
        if (amount is not { } value) return null;
        var decimals = CurrencyCatalogue.DecimalsOf(currencyCode);
        var trimmed = value / OneWithMostDecimals;
        return trimmed.Scale >= decimals ? trimmed : trimmed + new decimal(0, 0, 0, false, (byte)decimals);
    }
}
