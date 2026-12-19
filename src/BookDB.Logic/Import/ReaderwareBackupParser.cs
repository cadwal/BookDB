using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using CsvHelper;
using CsvHelper.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace BookDB.Logic.Import;

/// <summary>
/// Parses a Readerware native backup — either a pre-extracted folder or a zip archive.
/// All backup files are UTF-16 Big Endian encoded, no BOM. A backup without the DBCATALOG40 file may be another version's
/// and is read with a warning.
/// </summary>
public sealed class ReaderwareBackupParser : IBackupParser
{
    private readonly ILogger<ReaderwareBackupParser> _logger;

    public ReaderwareBackupParser(ILogger<ReaderwareBackupParser>? logger = null)
    {
        _logger = logger ?? NullLogger<ReaderwareBackupParser>.Instance;
    }

    /// <summary>
    /// Parse a backup. Path may be a .zip file or a folder.
    /// Returns the parsed backup without writing anything to the database.
    /// </summary>
    public async Task<ParsedBackup> ParseAsync(string path, CancellationToken cancellationToken = default)
    {
        if (Directory.Exists(path))
            return await Task.Run(() => ParseFolder(path, cancellationToken), cancellationToken);
        if (!File.Exists(path) || !path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException($"Path is not a valid backup zip or folder: {path}");

        var extractedFolder = Path.Combine(Path.GetTempPath(), $"bookdb_import_{Guid.NewGuid():N}");
        try
        {
            return await Task.Run(() =>
            {
                ZipFile.ExtractToDirectory(path, extractedFolder);
                return ParseFolder(extractedFolder, cancellationToken);
            }, cancellationToken);
        }
        finally
        {
            if (Directory.Exists(extractedFolder))
                Directory.Delete(extractedFolder, recursive: true);
        }
    }

    private ParsedBackup ParseFolder(string folder, CancellationToken cancellationToken)
    {
        var warnings = new List<ImportMessage>();

        if (!File.Exists(Path.Combine(folder, ReaderwareColumnCatalogue.VersionFile)))
            warnings.Add(new ImportMessage(ImportMessageKind.VersionFileMissing));

        var entries = new ImportLookupCache();
        entries.LoadAll(folder);
        var lists = new BackupLists(entries, LoadContributors(folder));

        var fullImages = LoadImageFile(folder, ReaderwareColumnCatalogue.FullImageFile, warnings);
        var thumbnailImages = LoadImageFile(folder, ReaderwareColumnCatalogue.ThumbnailImageFile, warnings);

        var books = ParseMainFile(folder, lists, warnings, cancellationToken);

        // Volumes and chapters come after the books: their warnings name the book
        var titles = books.GroupBy(book => book.RowKey).ToDictionary(group => group.Key, group => group.First().Title);
        var volumes = LoadVolumes(folder);
        var chapters = LoadChapters(folder, volumes, titles, lists, warnings);

        // Borrowers and loans come after the books: a loan's warnings name its book
        var borrowers = LoadBorrowers(folder, warnings);
        var loans = LoadLoans(folder, books, lists, warnings);

        cancellationToken.ThrowIfCancellationRequested();
        ReaderwareColumnCheck.Run(folder, books, volumes, warnings);

        return new ParsedBackup
        {
            Books = books,
            FullImagesByRowKey = fullImages,
            ThumbImagesByRowKey = thumbnailImages,
            Volumes = volumes,
            Chapters = chapters,
            Borrowers = borrowers,
            Loans = loans,
            Warnings = warnings
        };
    }

    private List<ParsedBook> ParseMainFile(
        string folder,
        BackupLists lists,
        List<ImportMessage> warnings,
        CancellationToken cancellationToken)
    {
        var path = Path.Combine(folder, ReaderwareColumnCatalogue.BookFile);
        if (!File.Exists(path))
            throw new FileNotFoundException($"READERWARE file not found in backup folder: {folder}");

        var books = new List<ParsedBook>();
        using var stream = File.OpenRead(path);
        using var reader = new StreamReader(stream, Encoding.BigEndianUnicode);
        var config = new CsvConfiguration(CultureInfo.InvariantCulture)
        {
            HasHeaderRecord = true,
            MissingFieldFound = null,
            BadDataFound = null
        };
        using var csv = new CsvReader(reader, config);

        if (!csv.Read())
            throw new InvalidDataException("Backup file appears empty or has no header row.");
        csv.ReadHeader();

        while (csv.Read())
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                books.Add(ParseRow(csv, lists, warnings));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Skipped row {Row} of the Readerware backup", csv.Parser.Row);
                warnings.Add(RowSkipped(csv));
            }
        }

        return books;
    }

    internal static ImportMessage RowSkipped(CsvReader csv) =>
        new(ImportMessageKind.RowSkipped, Book: BookName(csv), Value: csv.Parser.Row.ToString(CultureInfo.InvariantCulture));

    private static string? BookName(CsvReader csv) => NullIfEmpty(csv.GetField("TITLE")) ?? NullIfEmpty(csv.GetField("ROWKEY"));

    private static ParsedBook ParseRow(
        CsvReader csv,
        BackupLists lists,
        List<ImportMessage> warnings)
    {
        var row = new RowReader(csv, lists, warnings, () => BookName(csv));

        var rowKey = row.Int("ROWKEY");
        // Any key above 0 means signed, also one that names no row, so nothing is lost with a missing entry.
        var signedKey = row.Int("SIGNED");
        var signedEntry = lists.Entries.Resolve(ReaderwareColumnCatalogue.SignedList, signedKey);
        if (signedEntry is not null && !string.Equals(signedEntry.Trim(), ReaderwareColumnCatalogue.SignedEntry, StringComparison.OrdinalIgnoreCase))
        {
            warnings.Add(new ImportMessage(
                ImportMessageKind.UnmappedValue,
                Book: BookName(csv),
                Field: "SIGNED",
                Value: signedEntry.Length > ReaderwareColumnCheck.LongestValueShown ? signedEntry[..ReaderwareColumnCheck.LongestValueShown] : signedEntry));
        }
        var salePrice = row.Decimal("SALE_PRICE");
        var saleDate = row.Date("SALE_DATE");
        // A zero sale price counts only beside a sale date: a book given away.
        if (salePrice is 0m && saleDate is null) salePrice = null;

        var book = new ParsedBook
        {
            RowKey = rowKey,
            Title = csv.GetField("TITLE") ?? string.Empty,
            Subtitle = NullIfEmpty(csv.GetField("SUBTITLE")),
            AltTitle = NullIfEmpty(csv.GetField("ALT_TITLE")),
            Isbn = NullIfEmpty(csv.GetField("ISBN")),
            AmazonAsin = NullIfEmpty(csv.GetField("AM_ASIN")),
            PubPlace = row.ListEntry("PUB_PLACE", "PUBLICATION_PLACE_LIST"),
            PubDate = NullIfEmpty(csv.GetField("RELEASE_DATE")),
            CopyrightDate = NullIfEmpty(csv.GetField("COPYRIGHT_DATE")),
            Pages = row.Int("PAGES") is > 0 and var pages ? pages : null,
            Copies = Math.Max(1, row.Int("COPIES")),
            SeriesNumber = NullIfZero(NullIfEmpty(csv.GetField("SERIES_NUMBER"))),
            Signed = signedKey > 0,
            OutOfPrint = row.Bool("OUT_OF_PRINT"),
            Favorite = row.Bool("FAVORITE"),
            Keywords = NullIfEmpty(csv.GetField("KEYWORDS")),
            Comments = NullIfEmpty(csv.GetField("MY_COMMENTS")),
            BookInfo = NullIfEmpty(csv.GetField("PRODUCT_INFO")),
            ExternalId = NullIfEmpty(csv.GetField("EXTERNAL_ID")),
            MediaLink = NullIfEmpty(csv.GetField("MEDIA_URL")),
            PurchasePrice = row.NonZeroDecimal("PURCHASE_PRICE"),
            ListPrice = row.NonZeroDecimal("LIST_PRICE"),
            CurrencySymbol = NullIfEmpty(csv.GetField("CURRENCY_SYMBOL")),
            PurchaseDate = row.Date("PURCHASE_DATE"),
            Barcode = NullIfEmpty(csv.GetField("BARCODE")),
            UserNumber = NullIfEmpty(csv.GetField("USER_NUMBER")),
            SalePrice = salePrice,
            SaleDate = saleDate,
            BuyerWaiting = row.Bool("BUYER_WAITING"),
            DateLastUpdated = row.Date("DATE_LAST_UPDATED"),
            ReadCount = Math.Max(0, row.Int("READ_COUNT")),
            DateLastRead = row.Date("DATE_LAST_READ"),
            PublisherName = row.ListEntry("PUBLISHER", "PUBLISHER_LIST"),
            FormatName = row.ListEntry("FORMAT", "FORMAT_LIST"),
            EditionName = row.ListEntry("EDITION", "EDITION_LIST"),
            LanguageName = row.ListEntry("CONTENT_LANGUAGE", "LANGUAGE_LIST"),
            SeriesName = row.ListEntry("SERIES", "SERIES_LIST"),
            RatingName = row.ListEntry("MY_RATING", "MY_RATING_LIST"),
            ConditionName = row.ListEntry("ITEM_CONDITION", "CONDITION_LIST"),
            CoverConditionName = row.ListEntry("COVER_CONDITION", "CONDITION_LIST"),
            LocationName = row.ListEntry("LOCATION", "LOCATION_LIST"),
            OwnerName = row.ListEntry("OWNER", "OWNER_LIST"),
            StatusName = row.ListEntry("STATUS", "STATUS_LIST"),
            SourceName = row.ListEntry("SOURCE", "SOURCE_LIST"),
            PurchasePlaceName = row.ListEntry("PURCHASE_PLACE", "PURCHASE_PLACE_LIST"),
            ReadingLevelName = row.ListEntry("READING_LEVEL", "READING_LEVEL_LIST"),
            ResolvedCategoryNames = new[] { "CATEGORY1", "CATEGORY2", "CATEGORY3" }
                .Select(column => row.ListEntry(column, "CATEGORY_LIST")).OfType<string>().Distinct(StringComparer.Ordinal).ToList(),
        };

        book.Issn = NullIfEmpty(csv.GetField("ISSN"));
        book.Lccn = NullIfEmpty(csv.GetField("LCCN"));
        book.DeweyDecimal = NullIfEmpty(csv.GetField("DEWEY"));
        book.CallNumber = NullIfEmpty(csv.GetField("CALL_NUMBER"));

        book.Dimensions = NullIfEmpty(csv.GetField("DIMENSIONS"));
        (book.Weight, book.WeightUnit) = row.Weight("WEIGHT");

        book.ValuationDate = row.Date("VALUATION_DATE");
        // A zero item value counts only beside a valuation date, as a zero sale price does beside a sale date.
        book.ItemValue = book.ValuationDate is null ? row.NonZeroDecimal("ITEM_VALUE") : row.Decimal("ITEM_VALUE");

        book.AmazonNewValue = row.NonZeroDecimal("NEW_VALUE");
        book.AmazonUsedValue = row.NonZeroDecimal("USED_VALUE");
        book.AmazonCollectibleValue = row.NonZeroDecimal("COLLECTIBLE_VALUE");
        book.AmazonNewCount = row.NullableInt("NEW_COUNT");
        book.AmazonUsedCount = row.NullableInt("USED_COUNT");
        book.AmazonCollectibleCount = row.NullableInt("COLLECTIBLE_COUNT");
        book.SalesRank = row.NullableInt("SALES_RANK") is { } salesRank and not 0 ? salesRank : null;

        book.LexileLevel = NullIfEmpty(csv.GetField("LEXILE_LEVEL"));

        book.DateEntered = row.Date("DATE_ENTERED");

        // A name that holds several authors ("[A, B, C]", "A / B", "A and B") is split later, by PersonNameHelper, which
        // every import path shares.
        foreach (var (column, role) in BookPeopleColumns)
        {
            if (row.Person(column) is { } person)
                book.ResolvedContributors.Add((role, person.DisplayName, person.SortName));
        }

        return book;
    }

    private static readonly (string Column, string Role)[] BookPeopleColumns =
    [
        ("AUTHOR", "Author"), ("AUTHOR2", "Author"), ("AUTHOR3", "Author"), ("AUTHOR4", "Author"), ("AUTHOR5", "Author"),
        ("AUTHOR6", "Author"), ("ILLUSTRATOR", "Illustrator"), ("TRANSLATOR", "Translator"), ("EDITOR", "Editor"),
    ];

    private static string? NullIfEmpty(string? text)
        => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private static string? NullIfZero(string? seriesNumber)
        => seriesNumber is "0" or "0.0" ? null : seriesNumber;

    private static Dictionary<int, ContributorRecord> LoadContributors(string folder)
    {
        var path = Path.Combine(folder, ReaderwareColumnCatalogue.ContributorFile);
        if (!File.Exists(path)) return [];

        var result = new Dictionary<int, ContributorRecord>();
        using var stream = File.OpenRead(path);
        using var reader = new StreamReader(stream, Encoding.BigEndianUnicode);
        var config = new CsvConfiguration(CultureInfo.InvariantCulture)
        {
            HasHeaderRecord = true,
            MissingFieldFound = null,
            BadDataFound = null
        };
        using var csv = new CsvReader(reader, config);

        if (!csv.Read())
            return result;
        csv.ReadHeader();

        while (csv.Read())
        {
            if (!ReaderwareColumnCheck.TryReadKey(csv.GetField("ROWKEY"), out var rowKey)) continue;
            // A person kept under only one of the two names is known by that one, as it is written.
            var name = NullIfEmpty(csv.GetField("NAME"));
            var sortName = NullIfEmpty(csv.GetField("SORT_NAME"));
            result[rowKey] = new ContributorRecord(name ?? sortName ?? string.Empty, sortName ?? name ?? string.Empty);
        }

        return result;
    }

    private Dictionary<int, List<(int ImageIndex, byte[] Data)>> LoadImageFile(
        string folder, string fileName, List<ImportMessage> warnings)
    {
        var path = Path.Combine(folder, fileName);
        if (!File.Exists(path)) return [];

        var result = new Dictionary<int, List<(int ImageIndex, byte[] Data)>>();
        using var stream = File.OpenRead(path);
        using var reader = new StreamReader(stream, Encoding.BigEndianUnicode);
        var config = new CsvConfiguration(CultureInfo.InvariantCulture)
        {
            HasHeaderRecord = true,
            MissingFieldFound = null,
            BadDataFound = null
        };
        using var csv = new CsvReader(reader, config);

        if (!csv.Read())
            return result;
        csv.ReadHeader();

        while (csv.Read())
        {
            if (!ReaderwareColumnCheck.TryReadKey(csv.GetField("ROW_ID"), out var rowId)) continue;
            if (!ReaderwareColumnCheck.TryReadKey(csv.GetField("IMAGE_INDEX"), out var imageIndex)) continue;
            var hexData = csv.GetField("IMAGE_DATA");
            if (string.IsNullOrWhiteSpace(hexData)) continue;

            try
            {
                var trimmed = hexData.Trim();
                if (trimmed.Length < 8)
                {
                    warnings.Add(ImageMessage(ImportMessageKind.ImageDataTooShort, fileName, rowId));
                    continue;
                }
                // Decode here rather than keeping the hex string: the whole catalog's images
                // sit in this dictionary at once, and hex-as-UTF-16 is 4x the decoded size.
                var bytes = Convert.FromHexString(trimmed);
                if (!IsRecognizedImage(bytes))
                {
                    warnings.Add(ImageMessage(ImportMessageKind.ImageFormatUnrecognized, fileName, rowId));
                    continue;
                }

                if (!result.TryGetValue(rowId, out var list))
                {
                    list = [];
                    result[rowId] = list;
                }
                list.Add((imageIndex, bytes));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Image data of {FileName} row {RowId} is not valid", fileName, rowId);
                warnings.Add(ImageMessage(ImportMessageKind.ImageDataInvalid, fileName, rowId));
            }
        }

        return result;
    }

    private static ImportMessage ImageMessage(ImportMessageKind kind, string fileName, int rowId) =>
        new(kind, Book: rowId.ToString(CultureInfo.InvariantCulture), Field: fileName);

    /// <summary>
    /// True when the leading bytes match a supported raster format: JPEG, PNG, GIF, or BMP.
    /// Readerware stores covers mostly as JPEG with a few GIFs; PNG/BMP are accepted for safety.
    /// </summary>
    private static bool IsRecognizedImage(byte[] data)
    {
        if (data.Length >= 3 && data[0] == 0xFF && data[1] == 0xD8 && data[2] == 0xFF) return true;          // JPEG
        if (data.Length >= 4 && data[0] == 0x89 && data[1] == 0x50 && data[2] == 0x4E && data[3] == 0x47) return true; // PNG
        if (data.Length >= 3 && data[0] == 0x47 && data[1] == 0x49 && data[2] == 0x46) return true;          // GIF
        if (data.Length >= 2 && data[0] == 0x42 && data[1] == 0x4D) return true;                          // BMP
        return false;
    }

    // A volume's or chapter's text counts as written, whitespace included, once it is not empty: the same rule that
    // decides which of a library's volumes are real (a title of spaces keeps its volume).
    private static string? RealText(string? text) =>
        string.IsNullOrEmpty(text) ? null : string.IsNullOrWhiteSpace(text) ? text : text.Trim();

    private static string BookName(IReadOnlyDictionary<int, string> titles, int bookRowKey) =>
        titles.TryGetValue(bookRowKey, out var title) && title.Length > 0
            ? title
            : bookRowKey.ToString(CultureInfo.InvariantCulture);

    private static List<ParsedVolume> LoadVolumes(string folder)
    {
        var result = new List<ParsedVolume>();
        ReadRows(folder, ReaderwareColumnCatalogue.VolumeFile, csv =>
        {
            if (!ReaderwareColumnCheck.TryReadKey(csv.GetField("ROWKEY"), out var rowKey)) return;
            if (!ReaderwareColumnCheck.TryReadKey(csv.GetField("BOOK_ID"), out var bookRowKey)) return;
            if (!ReaderwareColumnCheck.TryReadKey(csv.GetField("VOL_NUMBER"), out var volumeNumber)) return;
            result.Add(new ParsedVolume(rowKey, bookRowKey, volumeNumber, RealText(csv.GetField("VOL_TITLE"))));
        });
        return result;
    }

    // The four people columns name rows of CONTRIBUTOR, as a book's do, and a key with no such row is no person and is named.
    private static readonly (string Column, string Role)[] ChapterPeopleColumns =
    [
        ("CHP_AUTHOR", "Author"), ("CHP_ILLUSTRATOR", "Illustrator"), ("CHP_TRANSLATOR", "Translator"), ("CHP_EDITOR", "Editor"),
    ];

    private static List<ParsedChapter> LoadChapters(
        string folder,
        IReadOnlyList<ParsedVolume> volumes,
        IReadOnlyDictionary<int, string> titles,
        BackupLists lists,
        List<ImportMessage> warnings)
    {
        var volumeBooks = volumes.GroupBy(volume => volume.VolumeRowKey).ToDictionary(group => group.Key, group => group.First().BookRowKey);
        var result = new List<ParsedChapter>();
        ReadRows(folder, ReaderwareColumnCatalogue.ChapterFile, csv =>
        {
            if (!ReaderwareColumnCheck.TryReadKey(csv.GetField("ROWKEY"), out var rowKey)) return;
            if (!ReaderwareColumnCheck.TryReadKey(csv.GetField("VOL_ID"), out var volumeRowKey)) return;
            if (!ReaderwareColumnCheck.TryReadKey(csv.GetField("CHP_NUMBER"), out var chapterNumber)) return;

            var row = new RowReader(csv, lists, warnings,
                () => volumeBooks.TryGetValue(volumeRowKey, out var bookRowKey) ? BookName(titles, bookRowKey) : rowKey.ToString(CultureInfo.InvariantCulture),
                ReaderwareColumnCatalogue.ChapterFile);
            var people = new List<ParsedChapterPerson>();
            foreach (var (column, role) in ChapterPeopleColumns)
            {
                if (row.Person(column) is { } person) people.Add(new ParsedChapterPerson(role, person.DisplayName));
            }

            result.Add(new ParsedChapter(
                rowKey, volumeRowKey, chapterNumber,
                Title: RealText(csv.GetField("CHP_TITLE")),
                RatingName: row.ListEntry("CHP_MY_RATING", "MY_RATING_LIST"),
                Favorite: row.Bool("CHP_FAVORITE"),
                ReadCount: Math.Max(0, row.Int("CHP_READ_COUNT")),
                Comments: RealText(csv.GetField("CHP_COMMENTS")),
                MediaLink: RealText(csv.GetField("CHP_MEDIA_URL")),
                People: people));
        });
        return result;
    }

    private static List<ParsedBorrower> LoadBorrowers(string folder, List<ImportMessage> warnings)
    {
        var result = new List<ParsedBorrower>();
        ReadRows(folder, ReaderwareColumnCatalogue.BorrowerFile, csv =>
        {
            if (!ReaderwareColumnCheck.TryReadKey(csv.GetField("BRWR_ROWKEY"), out var rowKey)) return;

            string? Field(string column) => NullIfEmpty(csv.GetField(column));
            var firstName = Field("BRWR_FNAME");
            var lastName = Field("BRWR_LNAME");
            var name = $"{firstName} {lastName}".Trim();
            if (name.Length == 0) name = Field("BRWR_ORG") ?? rowKey.ToString(CultureInfo.InvariantCulture);
            result.Add(new ParsedBorrower(
                rowKey, firstName, lastName, Field("BRWR_ID"), Field("BRWR_ORG"), Field("BRWR_ADDR1"), Field("BRWR_ADDR2"),
                Field("BRWR_CITY"), Field("BRWR_STATE"), Field("BRWR_ZIP"), Field("BRWR_PHONE1"), Field("BRWR_PHONE2"),
                Field("BRWR_EMAIL"), Field("BRWR_FAX"), BorrowerStatus(Field("BRWR_STATUS"), warnings, name)));
        });
        return result;
    }

    // Readerware's status is 0 (active) or 1 (inactive), and BookDB seeds the same two. Anything else, text that is
    // no number included, comes across active, said so; an empty one is Readerware's default.
    private static int BorrowerStatus(string? text, List<ImportMessage> warnings, string name)
    {
        if (text is null) return 0;
        if (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var status) && status is 0 or 1)
            return status;
        warnings.Add(new ImportMessage(ImportMessageKind.BorrowerStatusUnknown, Book: name, Value: text));
        return 0;
    }

    private static List<ParsedLoan> LoadLoans(
        string folder,
        IReadOnlyList<ParsedBook> books,
        BackupLists lists,
        List<ImportMessage> warnings)
    {
        var titles = books.GroupBy(book => book.RowKey).ToDictionary(group => group.Key, group => group.First().Title);
        var result = new List<ParsedLoan>();
        ReadRows(folder, ReaderwareColumnCatalogue.LoanFile, csv =>
        {
            if (!ReaderwareColumnCheck.TryReadKey(csv.GetField("LN_ROWKEY"), out var rowKey)) return;
            if (!ReaderwareColumnCheck.TryReadKey(csv.GetField("LN_ITEM_ROWKEY"), out var bookRowKey)) return;
            if (!ReaderwareColumnCheck.TryReadKey(csv.GetField("LN_BRWR_ROWKEY"), out var borrowerRowKey)) return;

            var row = new RowReader(csv, lists, warnings,
                () => titles.TryGetValue(bookRowKey, out var title) && title.Length > 0
                    ? title
                    : bookRowKey.ToString(CultureInfo.InvariantCulture),
                ReaderwareColumnCatalogue.LoanFile);
            result.Add(new ParsedLoan(
                rowKey, bookRowKey, borrowerRowKey,
                row.UtcDate("LN_OUT_DATE"), row.UtcDate("LN_DUE_DATE"), row.UtcDate("LN_IN_DATE"),
                rowKey.ToString(CultureInfo.InvariantCulture)));
        });
        return result;
    }

    // A missing or empty file is no rows; a file with a header reads row by row, however the columns are ordered.
    private static void ReadRows(string folder, string file, Action<CsvReader> onRow)
    {
        var path = Path.Combine(folder, file);
        if (!File.Exists(path) || new FileInfo(path).Length == 0) return;

        using var reader = new StreamReader(path, Encoding.BigEndianUnicode);
        using var csv = new CsvReader(reader, new CsvConfiguration(CultureInfo.InvariantCulture)
        {
            HasHeaderRecord = true,
            MissingFieldFound = null,
            BadDataFound = null,
        });
        if (!csv.Read()) return;
        csv.ReadHeader();
        while (csv.Read())
            onRow(csv);
    }

    /// <summary>
    /// Reads the dates, prices, numbers, yes/no values, list entries and people of one row. A field with text that does not
    /// read takes no value from it, and what the row belongs to (its book, borrower or loaned book), the column and the
    /// text are named in the warnings; an empty field is simply absent. <paramref name="file"/> prefixes the column outside the book file.
    /// </summary>
    private sealed class RowReader(
        CsvReader csv,
        BackupLists lists,
        List<ImportMessage> warnings,
        Func<string?> describe,
        string? file = null)
    {
        // Readerware writes a point and no thousands separator, so a comma is never guessed at: 12,50 would read as 1250.
        private const NumberStyles AmountStyle = NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint;

        public int Int(string column)
        {
            var text = Text(column);
            if (text is null) return -1;
            if (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value)) return value;
            Unreadable(column, text);
            return -1;
        }

        public int? NullableInt(string column)
        {
            var text = Text(column);
            if (text is null) return null;
            if (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value)) return value;
            Unreadable(column, text);
            return null;
        }

        public bool Bool(string column)
        {
            var text = Text(column);
            if (text is null) return false;
            if (bool.TryParse(text, out var value)) return value;
            Unreadable(column, text);
            return false;
        }

        public decimal? Decimal(string column)
        {
            var text = Text(column);
            if (text is null) return null;
            if (decimal.TryParse(text, AmountStyle, CultureInfo.InvariantCulture, out var value)) return value;
            Unreadable(column, text);
            return null;
        }

        // Readerware writes 0.00 into a price or value nobody entered, so a zero is none.
        public decimal? NonZeroDecimal(string column) => Decimal(column) is { } value and not 0m ? value : null;

        public DateTime? Date(string column)
        {
            var text = Text(column);
            if (text is null) return null;
            if (DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out var value)) return value;
            Unreadable(column, text);
            return null;
        }

        // A date with no time is midnight UTC on that date, as the loans the app writes are kept.
        public DateTime? UtcDate(string column)
        {
            var text = Text(column);
            if (text is null) return null;
            if (DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var value)) return value;
            Unreadable(column, text);
            return null;
        }

        public (decimal? Weight, string? Unit) Weight(string column)
        {
            var text = Text(column);
            if (text is null) return (null, null);
            var weight = ReaderwareWeight.Parse(text);
            if (weight.Weight is null) Unreadable(column, text);
            return weight;
        }

        // Readerware writes -1 for no entry. Any key above 0 that names no row is named.
        public string? ListEntry(string column, string listFile)
        {
            var key = Int(column);
            if (key <= 0) return null;
            var entry = lists.Entries.Resolve(listFile, key);
            if (entry is null) KeyNamesNothing(column, key);
            return entry;
        }

        public ContributorRecord? Person(string column)
        {
            var key = Int(column);
            if (key <= 0) return null;
            if (lists.People.TryGetValue(key, out var person)) return person.DisplayName.Length > 0 ? person : null;
            KeyNamesNothing(column, key);
            return null;
        }

        private void KeyNamesNothing(string column, int key) => warnings.Add(new ImportMessage(
            ImportMessageKind.KeyNamesNothing,
            Book: describe(),
            Field: file is null ? column : ReaderwareColumnCheck.FieldName(file, column),
            Value: key.ToString(CultureInfo.InvariantCulture)));

        private string? Text(string column) => NullIfEmpty(csv.GetField(column));

        private void Unreadable(string column, string text) => warnings.Add(new ImportMessage(
            ImportMessageKind.UnreadableValue,
            Book: describe(),
            Field: file is null ? column : ReaderwareColumnCheck.FieldName(file, column),
            Value: text.Length > ReaderwareColumnCheck.LongestValueShown ? text[..ReaderwareColumnCheck.LongestValueShown] : text));
    }

    private sealed record ContributorRecord(string DisplayName, string SortName);

    /// <summary>What a key on a book's or chapter's row names: an entry of a list file, or a person.</summary>
    private sealed record BackupLists(ImportLookupCache Entries, Dictionary<int, ContributorRecord> People);
}
