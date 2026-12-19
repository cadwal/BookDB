namespace BookDB.Models.Results;

/// <summary>
/// The tables a migration copies, in FK-safe insertion order. The migration layer stays localization-free and
/// emits these enum values; the Desktop layer maps each to a localized label (images are an explicit row).
/// </summary>
public enum MigrationTable
{
    Collection, Person, ContributorRole, Publisher, Series, Category, Condition, Edition, Format,
    Language, Location, Owner, PurchasePlace, Rating, ReadingLevel, Source, Status, BorrowerStatus,
    BookImageType, Book, Settings, SavedSearch, BatchQueueItem, BookContributor,
    BookCategory, BookImage, BookVolume, BookChapter, BookChapterContributor, Borrower, Loan, PersonCleanupIgnore,
}
