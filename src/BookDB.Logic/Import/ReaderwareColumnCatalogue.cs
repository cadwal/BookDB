using System;
using System.Collections.Generic;
using System.Linq;

namespace BookDB.Logic.Import;

/// <summary>What the import does with one Readerware column.</summary>
public enum ReaderwareColumnUse
{
    /// <summary>The import reads it: its value comes across, or it links one row to another.</summary>
    Imported,

    /// <summary>
    /// Left out on purpose and never reported: Readerware's screens (<c>TYPE</c>), its last run, its counts of the images
    /// the image files hold, the backup's format stamp and a person's default role, which BookDB takes from the book
    /// column the person sits in.
    /// </summary>
    Ignored,

    /// <summary>
    /// The import does not bring it across, because BookDB keeps no place for it or, for a person's details, nothing
    /// imports them yet. A value other than the column's default is named in the warnings.
    /// </summary>
    Unmapped,
}

/// <summary>When an unmapped column's value counts as its default, beyond the values the column lists.</summary>
public enum ReaderwareDefaultRule
{
    /// <summary>Only the listed values, and an empty one.</summary>
    Listed,

    /// <summary>A loan's copy id is its book's row key unless the book has several copies.</summary>
    SameAsLoanedBook,

    /// <summary>
    /// Readerware keeps a lent book's loan state on the book row: <c>FILLER1</c> is <c>1</c> and <c>FILLER2</c> the
    /// date it went out. That copy of what <c>LOANS</c> holds is not reported; any other value is.
    /// </summary>
    OpenLoanState,
}

/// <summary>
/// One Readerware column: its name, what the import does with it, and, when unmapped, the values that stand for
/// "nothing here" in it, beside the empty value.
/// </summary>
public sealed record ReaderwareColumn(
    string Name,
    ReaderwareColumnUse Use,
    IReadOnlyList<string> Defaults,
    ReaderwareDefaultRule DefaultRule = ReaderwareDefaultRule.Listed)
{
    public bool IsListedDefault(string value) => value.Length == 0 || Defaults.Contains(value);
}

/// <summary>
/// Every column of every file the import reads, as Readerware 4 writes them, each marked imported, ignored or
/// unmapped. A column a backup has and this list does not is reported as unknown, which is how a Readerware version
/// with more columns shows up.
/// </summary>
public static class ReaderwareColumnCatalogue
{
    public const string BookFile = "READERWARE";
    public const string ContributorFile = "CONTRIBUTOR";
    public const string FullImageFile = "FULL_IMAGES";
    public const string ThumbnailImageFile = "THUMB_IMAGES";
    public const string VolumeFile = "READERWARE_VOLUMES";
    public const string ChapterFile = "READERWARE_CHAPTERS";
    public const string LoanFile = "LOANS";
    public const string BorrowerFile = "BORROWER";
    public const string VersionFile = "DBCATALOG40";
    public const string SignedList = "SIGNED_LIST";

    /// <summary>The one entry Readerware puts in <c>SIGNED_LIST</c>, which BookDB's yes/no holds.</summary>
    public const string SignedEntry = "Signed";

    private static readonly string[] NoListEntry = ["-1"];
    private static readonly string[] Zero = ["0", "0.0", "0.00"];
    private static readonly string[] False = ["false"];

    private static ReaderwareColumn In(string name) => new(name, ReaderwareColumnUse.Imported, []);
    private static ReaderwareColumn Out(string name) => new(name, ReaderwareColumnUse.Ignored, []);
    private static ReaderwareColumn Unmapped(string name, params string[] defaults) =>
        new(name, ReaderwareColumnUse.Unmapped, defaults);

    private static IEnumerable<ReaderwareColumn> Numbered(string prefix, int count, Func<string, ReaderwareColumn> column) =>
        Enumerable.Range(1, count).Select(i => column(prefix + i.ToString(System.Globalization.CultureInfo.InvariantCulture)));

    private static readonly ReaderwareColumn[] BookColumns =
    [
        In("ROWKEY"), In("TITLE"), In("ALT_TITLE"), In("SUBTITLE"),
        In("AUTHOR"), In("AUTHOR2"), In("AUTHOR3"), In("AUTHOR4"), In("AUTHOR5"), In("AUTHOR6"),
        In("ILLUSTRATOR"), In("TRANSLATOR"), In("EDITOR"), In("PUBLISHER"), In("PUB_PLACE"),
        In("RELEASE_DATE"), In("COPYRIGHT_DATE"), In("PAGES"), In("EDITION"), In("CONTENT_LANGUAGE"),
        In("SIGNED"), In("DIMENSIONS"), In("READING_LEVEL"), In("LEXILE_LEVEL"), In("COPIES"),
        In("BARCODE"), In("ISBN"), In("ISSN"), In("LCCN"), In("DEWEY"), In("CALL_NUMBER"), In("USER_NUMBER"),
        Out("TYPE"), In("FORMAT"), In("SERIES"), In("SERIES_NUMBER"), In("MY_RATING"), In("ITEM_CONDITION"),
        In("COVER_CONDITION"), In("CATEGORY1"), In("CATEGORY2"), In("CATEGORY3"), In("LOCATION"),
        In("KEYWORDS"), In("READ_COUNT"), In("DATE_LAST_READ"), In("PRODUCT_INFO"), In("MY_COMMENTS"),
        In("DATE_ENTERED"), In("DATE_LAST_UPDATED"), In("SOURCE"), In("PURCHASE_PRICE"), In("PURCHASE_DATE"),
        In("PURCHASE_PLACE"), In("LIST_PRICE"), In("ITEM_VALUE"), In("VALUATION_DATE"), In("CURRENCY_SYMBOL"),
        In("FAVORITE"), In("OUT_OF_PRINT"), In("MEDIA_URL"), In("OWNER"), In("STATUS"), In("EXTERNAL_ID"),
        Unmapped("INVENTORY", Zero), Out("IN_LAST_BATCH"), In("AM_ASIN"), In("SALE_PRICE"), In("SALE_DATE"),
        In("NEW_VALUE"), In("NEW_COUNT"), In("USED_VALUE"), In("USED_COUNT"), In("COLLECTIBLE_VALUE"),
        In("COLLECTIBLE_COUNT"), In("BUYER_WAITING"), In("WEIGHT"), In("SALES_RANK"),
        Out("THUMB_IMAGE_COUNT"), Out("FULL_IMAGE_COUNT"),
        .. Numbered("USER", 10, name => Unmapped(name)),
        .. Numbered("USERL", 10, name => Unmapped(name, NoListEntry)),
        new("FILLER1", ReaderwareColumnUse.Unmapped, Zero, ReaderwareDefaultRule.OpenLoanState),
        new("FILLER2", ReaderwareColumnUse.Unmapped, [], ReaderwareDefaultRule.OpenLoanState),
        .. Enumerable.Range(3, 8).Select(i => Unmapped("FILLER" + i.ToString(System.Globalization.CultureInfo.InvariantCulture))),
    ];

    private static readonly ReaderwareColumn[] ContributorColumns =
    [
        In("ROWKEY"), In("NAME"), In("SORT_NAME"), Out("ROLE1"), Out("ROLE2"), Out("ROLE3"),
        Unmapped("BIO"), Unmapped("FAVORITE", False), Unmapped("BIRTH_DATE"), Unmapped("BIRTH_PLACE"),
        Unmapped("DEATH_DATE"), Unmapped("DEATH_PLACE"), Unmapped("NOTES"), Unmapped("CONTRIB_URL"),
        Unmapped("IMAGE_DATA"), Unmapped("EXTERNAL_ID"), Unmapped("USER1"), Unmapped("USER2"),
        Unmapped("FILLER1", False), Unmapped("FILLER2"),
    ];

    private static readonly ReaderwareColumn[] ImageColumns =
    [
        In("ROWKEY"), In("ROW_ID"), In("IMAGE_INDEX"), In("IMAGE_DATA"),
        Unmapped("IMAGE_DESC"), Unmapped("FILLER1"), Unmapped("FILLER2"),
    ];

    private static readonly ReaderwareColumn[] VolumeColumns =
    [
        In("ROWKEY"), In("BOOK_ID"), In("VOL_NUMBER"), In("VOL_TITLE"),
        Unmapped("VOL_USER1"), Unmapped("VOL_USER2"), Unmapped("VOL_FILLER1"), Unmapped("VOL_FILLER2"),
    ];

    private static readonly ReaderwareColumn[] ChapterColumns =
    [
        In("ROWKEY"), In("VOL_ID"), In("CHP_NUMBER"), In("CHP_TITLE"),
        In("CHP_AUTHOR"), In("CHP_ILLUSTRATOR"), In("CHP_TRANSLATOR"), In("CHP_EDITOR"),
        In("CHP_MY_RATING"), In("CHP_FAVORITE"), In("CHP_READ_COUNT"), In("CHP_COMMENTS"), In("CHP_MEDIA_URL"),
        Unmapped("CHP_USER1"), Unmapped("CHP_USER2"), Unmapped("CHP_FILLER1"), Unmapped("CHP_FILLER2"),
    ];

    private static readonly ReaderwareColumn[] LoanColumns =
    [
        In("LN_ROWKEY"), In("LN_ITEM_ROWKEY"), In("LN_BRWR_ROWKEY"),
        new("LN_ITEM_COPY_ID", ReaderwareColumnUse.Unmapped, [], ReaderwareDefaultRule.SameAsLoanedBook),
        Unmapped("LN_STATUS", "0"), In("LN_OUT_DATE"), In("LN_DUE_DATE"), In("LN_IN_DATE"),
        Unmapped("LN_USER1"), Unmapped("LN_USER2"), Unmapped("LN_FILLER1"), Unmapped("LN_FILLER2"),
    ];

    private static readonly ReaderwareColumn[] BorrowerColumns =
    [
        In("BRWR_ROWKEY"), In("BRWR_FNAME"), In("BRWR_LNAME"), In("BRWR_ID"), In("BRWR_STATUS"),
        In("BRWR_EMAIL"), In("BRWR_PHONE1"), In("BRWR_PHONE2"), In("BRWR_FAX"), In("BRWR_ORG"),
        In("BRWR_ADDR1"), In("BRWR_ADDR2"), In("BRWR_CITY"), In("BRWR_STATE"), In("BRWR_ZIP"),
        Unmapped("BRWR_PATRON_TYPE", NoListEntry), Unmapped("BRWR_READING_LEVEL", NoListEntry),
        Unmapped("BRWR_LEXILE_LEVEL", Zero), Unmapped("BRWR_USER1"), Unmapped("BRWR_USER2"),
        Unmapped("BRWR_FILLER1"), Unmapped("BRWR_FILLER2"),
    ];

    private static readonly ReaderwareColumn[] VersionColumns = [Out("ROWKEY"), Out("EV"), Out("EV_DESC")];

    private static readonly ReaderwareColumn[] ListColumns = [In("ROWKEY"), In("LISTITEM")];

    /// <summary>Each file the import reads, with its columns in Readerware's order.</summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<ReaderwareColumn>> Files { get; } =
        new Dictionary<string, IReadOnlyList<ReaderwareColumn>>(StringComparer.Ordinal)
        {
            [BookFile] = BookColumns,
            [ContributorFile] = ContributorColumns,
            [FullImageFile] = ImageColumns,
            [ThumbnailImageFile] = ImageColumns,
            [VolumeFile] = VolumeColumns,
            [ChapterFile] = ChapterColumns,
            [LoanFile] = LoanColumns,
            [BorrowerFile] = BorrowerColumns,
            [VersionFile] = VersionColumns,
        }
        .Concat(ImportLookupCache.ListFileNames.Select(file =>
            new KeyValuePair<string, IReadOnlyList<ReaderwareColumn>>(file, ListColumns)))
        .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
}
