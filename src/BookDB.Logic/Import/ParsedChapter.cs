using System.Collections.Generic;

namespace BookDB.Logic.Import;

/// <summary>A person's part in a parsed chapter: the role's name and the person's display name from the backup.</summary>
public record ParsedChapterPerson(string Role, string DisplayName);

/// <summary>
/// A parsed chapter from READERWARE_CHAPTERS. Title, comments and link are as written, or null when empty (text of
/// spaces is kept, since it counts as real); <see cref="RatingName"/> is the chapter's entry in the backup's rating
/// list; <see cref="People"/> are those the author, illustrator, translator and editor columns name.
/// </summary>
public record ParsedChapter(
    int ChapterRowKey,
    int VolumeRowKey,
    int ChapterNumber,
    string? Title = null,
    string? RatingName = null,
    bool Favorite = false,
    int ReadCount = 0,
    string? Comments = null,
    string? MediaLink = null,
    IReadOnlyList<ParsedChapterPerson>? People = null)
{
    /// <summary>
    /// A chapter is real if it carries a title, a person, a rating, favourite, a read count above zero, comments
    /// or a link.
    /// </summary>
    public bool IsReal =>
        Title is not null || People is { Count: > 0 } || RatingName is not null || Favorite || ReadCount > 0
        || Comments is not null || MediaLink is not null;
}
