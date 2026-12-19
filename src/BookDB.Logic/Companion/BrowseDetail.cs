using System.Collections.Generic;

namespace BookDB.Logic.Companion;

/// <summary>
/// One book with every lookup already resolved to text: the companion holds no lookup tables of its own.
/// A seeded lookup row also carries its resource key, so a companion that has the same word in its own
/// resources can use that instead of the stored name. <paramref name="ImageTypeIds"/> are the desktop's own
/// image-type numbers.
/// </summary>
public sealed record BrowseDetail(
    int BookId,
    string Title,
    string? Subtitle,
    string? Authors,
    string? Series,
    string? Publisher,
    string? PubDate,
    string? Format,
    string? Language,
    int? Pages,
    string? Isbn,
    string? Collection,
    string? Comments,
    IReadOnlyList<int> ImageTypeIds)
{
    public string? FormatKey { get; init; }

    public string? LanguageKey { get; init; }

    /// <summary><see cref="Authors"/> one person at a time, in the same order.</summary>
    public IReadOnlyList<BrowseAuthor> AuthorRefs { get; init; } = [];
}
