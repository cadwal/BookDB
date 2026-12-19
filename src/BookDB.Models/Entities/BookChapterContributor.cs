namespace BookDB.Models.Entities;

/// <summary>
/// A person's part in one chapter (its author, illustrator, translator or editor), through the same
/// <see cref="Person"/> and <see cref="ContributorRole"/> rows a book's contributors use.
/// </summary>
public class BookChapterContributor
{
    public int BookChapterContributorId { get; set; }
    public int BookChapterId { get; set; }
    public int PersonId { get; set; }
    public int ContributorRoleId { get; set; }
    public BookChapter? Chapter { get; set; }
    public Person? Person { get; set; }
    public ContributorRole? ContributorRole { get; set; }
}
