using System.Globalization;
using BookDB.Text;

namespace BookDB.Mobile.Localization;

/// <summary>
/// Picks the form of a counted string, its <c>…_One</c> or <c>…_Other</c> resource, by the plural rule of the
/// language the resources are read in, and formats the count into it.
/// </summary>
public static class CountedText
{
    public static string Pick(long count, string oneFormat, string otherFormat)
        => PluralCategory.For(CultureInfo.CurrentUICulture, count) == PluralForm.One ? oneFormat : otherFormat;

    public static string Format(long count, string oneFormat, string otherFormat)
        => string.Format(CultureInfo.CurrentCulture, Pick(count, oneFormat, otherFormat), count);
}
