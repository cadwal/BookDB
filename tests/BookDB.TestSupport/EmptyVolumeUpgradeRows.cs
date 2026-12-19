using System;

namespace BookDB.TestSupport;

/// <summary>
/// Volumes of every shape the upgrade that removes Readerware's empty default volumes must tell apart, written for
/// each engine by its identifier quoting and its boolean literals. Volumes 1, 2 and 4 are empty: untitled empty
/// chapters, no chapters, and a '' title over a chapter whose text is all ''. Volume 3 is titled with empty chapters.
/// Volumes 5–11 are untitled, each with one empty chapter and one made real by a single field: title, rating,
/// favourite, read count, comments, link, person.
/// </summary>
internal static class EmptyVolumeUpgradeRows
{
    public const string RemainingVolumeIds = "3,5,6,7,8,9,10,11";
    public const string RemainingChapterIds = "3,4,6,7,8,9,10,11,12,13,14,15,16,17,18,19";

    public static string Sql(Func<string, string> quote, string trueLiteral, string falseLiteral)
    {
        string Q(string name) => quote(name);
        string Empty(int chapterId, int volumeId, int number) =>
            $"({chapterId}, {volumeId}, {number}, NULL, NULL, {falseLiteral}, 0, NULL, NULL)";

        var rating = $"(SELECT MIN({Q("RatingId")}) FROM {Q("Rating")})";
        var role = $"(SELECT MIN({Q("ContributorRoleId")}) FROM {Q("ContributorRole")})";

        return
            $"INSERT INTO {Q("Book")} ({Q("BookId")}, {Q("Title")}) VALUES (1, 'a'), (2, 'b');" +
            $"INSERT INTO {Q("Person")} ({Q("PersonId")}, {Q("DisplayName")}, {Q("SortName")}) VALUES (1, 'Jan Berglin', 'Berglin, Jan');" +
            $"INSERT INTO {Q("BookVolume")} ({Q("BookVolumeId")}, {Q("BookId")}, {Q("VolumeNumber")}, {Q("Title")}) VALUES " +
            "(1, 1, 1, NULL), (2, 1, 2, NULL), (3, 1, 3, 'Part one'), (4, 2, 1, ''), (5, 2, 2, NULL), (6, 2, 3, NULL)," +
            " (7, 2, 4, NULL), (8, 2, 5, NULL), (9, 2, 6, NULL), (10, 2, 7, NULL), (11, 2, 8, NULL);" +
            $"INSERT INTO {Q("BookChapter")} ({Q("BookChapterId")}, {Q("BookVolumeId")}, {Q("ChapterNumber")}, {Q("Title")}," +
            $" {Q("RatingId")}, {Q("Favorite")}, {Q("ReadCount")}, {Q("Comments")}, {Q("MediaLink")}) VALUES " +
            $"{Empty(1, 1, 1)}, {Empty(2, 1, 2)}, {Empty(3, 3, 1)}, {Empty(4, 3, 2)}," +
            $" (5, 4, 1, '', NULL, {falseLiteral}, 0, '', '')," +
            $" {Empty(6, 5, 1)}, (7, 5, 2, 'Prologue', NULL, {falseLiteral}, 0, NULL, NULL)," +
            $" {Empty(8, 6, 1)}, (9, 6, 2, NULL, {rating}, {falseLiteral}, 0, NULL, NULL)," +
            $" {Empty(10, 7, 1)}, (11, 7, 2, NULL, NULL, {trueLiteral}, 0, NULL, NULL)," +
            $" {Empty(12, 8, 1)}, (13, 8, 2, NULL, NULL, {falseLiteral}, 2, NULL, NULL)," +
            $" {Empty(14, 9, 1)}, (15, 9, 2, NULL, NULL, {falseLiteral}, 0, 'Read aloud', NULL)," +
            $" {Empty(16, 10, 1)}, (17, 10, 2, NULL, NULL, {falseLiteral}, 0, NULL, 'https://example.org/chapter')," +
            $" {Empty(18, 11, 1)}, {Empty(19, 11, 2)};" +
            $"INSERT INTO {Q("BookChapterContributor")} ({Q("BookChapterId")}, {Q("PersonId")}, {Q("ContributorRoleId")}) VALUES (19, 1, {role});";
    }
}
