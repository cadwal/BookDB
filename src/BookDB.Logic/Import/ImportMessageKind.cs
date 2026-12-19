namespace BookDB.Logic.Import;

/// <summary>
/// What an import message tells the user. The desktop words each kind from its resources, so a kind added here
/// without a resource fails a test; the exception text behind a failure goes to the log, never into a message.
/// </summary>
public enum ImportMessageKind
{
    /// <summary>The backup has no <c>DBCATALOG40</c> file, so it may not be a Readerware 4.x backup.</summary>
    VersionFileMissing,

    /// <summary>A malformed record. <c>Field</c> is the backup file, <c>Value</c> the start of the record.</summary>
    BadCsvData,

    /// <summary>
    /// A row of the book file could not be read and was left out. <c>Book</c> is the book's title, or its row key when it
    /// has none; <c>Value</c> the row's number in the file, its header counted.
    /// </summary>
    RowSkipped,

    /// <summary>An image was too short to be one and was left out. <c>Field</c> is the backup file, <c>Book</c> the row.</summary>
    ImageDataTooShort,

    /// <summary>An image is in a format the import does not read and was left out. <c>Field</c> is the backup file, <c>Book</c> the row.</summary>
    ImageFormatUnrecognized,

    /// <summary>An image's data is not valid and was left out. <c>Field</c> is the backup file, <c>Book</c> the row.</summary>
    ImageDataInvalid,

    /// <summary>
    /// A Readerware column the import does not bring across holds a value. <c>Book</c> is the
    /// row's book, person, borrower or list entry; <c>Field</c> the column, prefixed by its file outside the book
    /// file; <c>Value</c> the start of the value.
    /// </summary>
    UnmappedValue,

    /// <summary>
    /// The backup has a column the import does not know, as a later Readerware version would. <c>Field</c> is the
    /// column, prefixed by its file outside the book file.
    /// </summary>
    UnknownColumn,

    /// <summary>
    /// A date, price, number, yes/no or key does not read, so nothing comes across from it. <c>Book</c> is the book's
    /// title, or the row's own name or key where it belongs to no book; <c>Field</c> the column, prefixed by its file
    /// outside the book file; <c>Value</c> the start of the text.
    /// </summary>
    UnreadableValue,

    /// <summary>
    /// A person or list key of a book or chapter names no row of the backup's list, so the field takes no value from
    /// it. <c>Book</c> is the book's title, or its row key when it has none; <c>Field</c> the column, prefixed by its
    /// file outside the book file; <c>Value</c> the key.
    /// </summary>
    KeyNamesNothing,

    /// <summary>
    /// A borrower's status is not one BookDB has (0 active, 1 inactive), so the borrower came across active.
    /// <c>Book</c> is the borrower's name; <c>Value</c> the start of the status.
    /// </summary>
    BorrowerStatusUnknown,

    /// <summary>
    /// A loan was left out because its book did not come across. <c>Book</c> is the book's title, or its row
    /// number in the backup when the backup has no such book; <c>Value</c> the borrower's name.
    /// </summary>
    LoanBookMissing,

    /// <summary>
    /// A loan was left out because the backup has no such borrower. <c>Book</c> is the book's title; <c>Value</c>
    /// the borrower's row number in the backup.
    /// </summary>
    LoanBorrowerMissing,

    /// <summary>More than one copy of a book is out on loan; every loan came across. <c>Book</c> is its title.</summary>
    MoreThanOneCopyOut,

    /// <summary>
    /// A book already in the library has volumes of its own, so the backup's real volumes and chapters for it were not
    /// imported. <c>Book</c> is its title.
    /// </summary>
    VolumesKept,

    /// <summary>
    /// An earlier book of the backup has the same ISBN, so this one is not added as a book of its own. <c>Book</c> is its
    /// title, or its row key when it has none; <c>Value</c> the ISBN.
    /// </summary>
    IsbnRepeated,

    /// <summary>
    /// A name for one of the library's lists was filed under the library's own name, which the database takes as the same
    /// though it differs by more than letter case, as MySQL and MariaDB take a name with and without its accents, or its
    /// trailing space. <c>Value</c> is the backup's name; <c>LibraryValue</c> the library's.
    /// </summary>
    FiledUnderLibraryName,

    /// <summary>A batch of books failed as a whole. <c>Value</c> is the batch number.</summary>
    BatchFailed,

    /// <summary>The volumes and chapters could not be imported.</summary>
    VolumesAndChaptersFailed,

    /// <summary>The borrowers could not be imported, so no loans were either.</summary>
    BorrowersFailed,

    /// <summary>The borrowers came across but the loans could not be imported.</summary>
    LoansFailed,

    /// <summary>A book's cover images could not be saved. <c>Book</c> is its title.</summary>
    CoverImageFailed,

    /// <summary>A book's thumbnail images could not be saved. <c>Book</c> is its title.</summary>
    ThumbnailImageFailed,

    /// <summary>A book could not be imported. <c>Book</c> is its title.</summary>
    BookFailed,

    /// <summary>The import stopped on an unexpected failure.</summary>
    ImportFailed,
}
