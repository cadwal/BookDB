namespace BookDB.Logic.Books;

internal static class AsciiCase
{
    /// <summary>
    /// Lower-cases the ASCII letters alone, as SQLite's <c>lower()</c> does. A value compared with a lowered column
    /// is compared in this form as well as in <see cref="string.ToLowerInvariant"/>'s, which the other engines'
    /// <c>lower()</c> matches: with the full form alone, SQLite never finds a name that holds an Å.
    /// </summary>
    public static string ToLower(string value) =>
        string.Create(value.Length, value, static (lowered, source) =>
        {
            for (var i = 0; i < source.Length; i++)
                lowered[i] = char.IsAsciiLetterUpper(source[i]) ? char.ToLowerInvariant(source[i]) : source[i];
        });
}
