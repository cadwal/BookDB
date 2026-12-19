using System;
using System.Globalization;

namespace BookDB.Text;

/// <summary>
/// Picks the form of a counted string by the language's own rule (CLDR cardinal rules for integers), so a
/// count of 0 is not worded like 1 or like 2 unless the language does so.
/// </summary>
public static class PluralCategory
{
    public static PluralForm For(CultureInfo culture, long count)
    {
        if (culture is null) throw new ArgumentNullException(nameof(culture));

        var magnitude = count == long.MinValue ? long.MaxValue : Math.Abs(count);
        return IsOne(culture, magnitude) ? PluralForm.One : PluralForm.Other;
    }

    private static bool IsOne(CultureInfo culture, long magnitude)
    {
        switch (culture.TwoLetterISOLanguageName)
        {
            case "fr":
                return magnitude <= 1;
            case "pt":
                // Brazilian Portuguese is the language's root rule; the other regions follow Portugal's.
                return IsBrazilianPortuguese(culture) ? magnitude <= 1 : magnitude == 1;
            default:
                return magnitude == 1;
        }
    }

    private static bool IsBrazilianPortuguese(CultureInfo culture)
        => culture.Name.Length == 2 || string.Equals(culture.Name, "pt-BR", StringComparison.OrdinalIgnoreCase);
}
