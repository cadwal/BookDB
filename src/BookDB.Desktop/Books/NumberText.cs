using System;
using System.Globalization;
using System.Linq;

namespace BookDB.Desktop.Books;

/// <summary>
/// Reads a typed number. .NET takes a thousands separator anywhere before the decimals, so the other language's decimal
/// sign passes for one (<c>12,5</c> in English is 125); here it must stand where the thousands fall.
/// </summary>
internal static class NumberText
{
    private const NumberStyles Styles = NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint | NumberStyles.AllowThousands;

    public static decimal? Parse(string text, CultureInfo culture)
    {
        if (!decimal.TryParse(text, Styles, culture, out var number))
            return null;

        var wholePart = WithPlainSpaces(text.Split(culture.NumberFormat.NumberDecimalSeparator)[0].TrimStart('-', '+', '\u2212'));
        var grouped = WithPlainSpaces(Math.Abs(decimal.Truncate(number)).ToString("N0", culture));
        return wholePart.All(char.IsAsciiDigit) || wholePart == grouped ? number : null;
    }

    // Swedish and French group with no-break spaces, which nobody types.
    private static string WithPlainSpaces(string text) => text.Replace('\u00A0', ' ').Replace('\u202F', ' ');
}
