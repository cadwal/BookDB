using System;
using System.Linq;

namespace BookDB.Logic.Books;

public static class SeriesNumberText
{
    private const string ZeroDecimal = ".0";

    /// <summary>
    /// A series number as it is shown: what the library holds, less the ".0" after a whole number. Anything else is the
    /// user's own text ("01", "1,000", "(2)") and stays as it is.
    /// </summary>
    public static string ForDisplay(string? seriesNumber)
    {
        if (string.IsNullOrWhiteSpace(seriesNumber)) return string.Empty;
        if (!seriesNumber.EndsWith(ZeroDecimal, StringComparison.Ordinal)) return seriesNumber;
        var whole = seriesNumber[..^ZeroDecimal.Length];
        return whole.Length > 0 && whole.All(char.IsAsciiDigit) ? whole : seriesNumber;
    }
}
