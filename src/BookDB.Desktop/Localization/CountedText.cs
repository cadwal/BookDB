using System.Globalization;
using BookDB.Text;

namespace BookDB.Desktop.Localization;

/// <summary>
/// Picks the form of a counted string, its <c>…_One</c> or <c>…_Other</c> resource, by the plural rule of the
/// language the resources are read in.
/// </summary>
public static class CountedText
{
    public static string Pick(long count, string oneFormat, string otherFormat)
        => PluralCategory.For(Resources.Culture ?? CultureInfo.CurrentUICulture, count) == PluralForm.One
            ? oneFormat
            : otherFormat;
}
