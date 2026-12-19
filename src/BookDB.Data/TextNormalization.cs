using System;
using System.Diagnostics.CodeAnalysis;
using System.Text;

namespace BookDB.Data;

/// <summary>
/// The library keeps text in Unicode composed form (NFC), so an "å" typed as one code point and one sent as
/// "a" plus a combining ring are the same value to sort, search and match. <see cref="DbContexts.BookDbContext"/>
/// applies it to every string it saves; a write or a comparison that bypasses <c>SaveChanges</c> applies it itself.
/// </summary>
public static class TextNormalization
{
    [return: NotNullIfNotNull(nameof(value))]
    public static string? ToComposedForm(string? value)
    {
        if (value is null)
            return null;
        try
        {
            return value.IsNormalized(NormalizationForm.FormC) ? value : value.Normalize(NormalizationForm.FormC);
        }
        catch (ArgumentException)
        {
            // A lone surrogate cannot be normalized. The text is kept as it came rather than lost, or the
            // whole save failed, over one character.
            return value;
        }
    }

    /// <summary>Ordinal, case-insensitive equality on the composed form: the import's name caches, which must
    /// match a decomposed name to the composed row it was saved as.</summary>
    public static StringComparer IgnoreCaseAndComposition { get; } = new ComposedOrdinalIgnoreCaseComparer();

    private sealed class ComposedOrdinalIgnoreCaseComparer : StringComparer
    {
        public override int Compare(string? x, string? y) =>
            OrdinalIgnoreCase.Compare(ToComposedForm(x), ToComposedForm(y));

        public override bool Equals(string? x, string? y) =>
            OrdinalIgnoreCase.Equals(ToComposedForm(x), ToComposedForm(y));

        public override int GetHashCode(string obj) =>
            OrdinalIgnoreCase.GetHashCode(ToComposedForm(obj));
    }
}
