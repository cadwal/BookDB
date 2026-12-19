using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using BookDB.Data.DbContexts;
using BookDB.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BookDB.TestSupport;

/// <summary>
/// A titled volume with one chapter that has every field Readerware keeps for it, its author the book's own person,
/// for the backup, restore and move round-trips to check.
/// </summary>
internal static class VolumeAndChapterContents
{
    public const string VolumeTitle = "The Early Years";
    public const string ChapterTitle = "The Analytical Engine";
    public const string RatingName = "Chapter rating";

    public static void Add(BookDbContext db, int bookId, int personId, int contributorRoleId)
    {
        var chapter = new BookChapter
        {
            ChapterNumber = 2,
            Title = ChapterTitle,
            Rating = new Rating { Name = RatingName, NumericValue = 4 },
            Favorite = true,
            ReadCount = 3,
            Comments = "Read aloud twice.",
            MediaLink = "https://example.org/chapter-2",
        };
        chapter.Contributors.Add(new BookChapterContributor { PersonId = personId, ContributorRoleId = contributorRoleId });
        var volume = new BookVolume { BookId = bookId, VolumeNumber = 1, Title = VolumeTitle };
        volume.Chapters.Add(chapter);
        db.BookVolumes.Add(volume);
    }

    public static async Task AssertCarriedAsync(BookDbContext db, CancellationToken cancellationToken)
    {
        var bookId = await db.Books.Select(book => book.BookId).SingleAsync(cancellationToken);
        var volume = await db.BookVolumes.SingleAsync(cancellationToken);
        Assert.Equal(bookId, volume.BookId);
        Assert.Equal(1, volume.VolumeNumber);
        Assert.Equal(VolumeTitle, volume.Title);

        var chapter = await db.BookChapters.SingleAsync(cancellationToken);
        Assert.Equal(volume.BookVolumeId, chapter.BookVolumeId);
        Assert.Equal(2, chapter.ChapterNumber);
        Assert.Equal(ChapterTitle, chapter.Title);
        Assert.True(chapter.Favorite);
        Assert.Equal(3, chapter.ReadCount);
        Assert.Equal("Read aloud twice.", chapter.Comments);
        Assert.Equal("https://example.org/chapter-2", chapter.MediaLink);
        Assert.NotNull(chapter.RatingId);
        var rating = await db.Ratings
            .Where(candidate => candidate.RatingId == chapter.RatingId)
            .Select(candidate => candidate.Name)
            .SingleAsync(cancellationToken);
        Assert.Equal(RatingName, rating);

        var contributor = await db.BookChapterContributors.SingleAsync(cancellationToken);
        Assert.Equal(chapter.BookChapterId, contributor.BookChapterId);
        var bookContributor = await db.BookContributors.SingleAsync(cancellationToken);
        Assert.Equal(bookContributor.PersonId, contributor.PersonId);
        Assert.Equal(bookContributor.ContributorRoleId, contributor.ContributorRoleId);
    }
}
