namespace BookDB.Logic.Import;

/// <summary>
/// One thing the import tells the user: a warning from reading the backup, or, from writing it, a failure or a note. It
/// carries the facts and no wording; <see cref="Kind"/> says which of <c>Book</c>, <c>Field</c>, <c>Value</c> and
/// <c>LibraryValue</c> are set. <c>Book</c> is a title, or the number of the backup row a book stands for.
/// </summary>
public sealed record ImportMessage(
    ImportMessageKind Kind,
    string? Book = null,
    string? Field = null,
    string? Value = null,
    string? LibraryValue = null)
{
    /// <summary>
    /// Whether the import failed to write something. Anything else it reports, such as a book keeping its own volumes
    /// or a loan the backup cannot place, is a note: the import did what the backup allows.
    /// </summary>
    public bool IsFailure => Kind is ImportMessageKind.BatchFailed or ImportMessageKind.VolumesAndChaptersFailed
        or ImportMessageKind.BorrowersFailed or ImportMessageKind.LoansFailed or ImportMessageKind.CoverImageFailed
        or ImportMessageKind.ThumbnailImageFailed or ImportMessageKind.BookFailed or ImportMessageKind.ImportFailed;
}
