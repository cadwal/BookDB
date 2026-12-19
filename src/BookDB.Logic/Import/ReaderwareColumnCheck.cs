using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using CsvHelper;
using CsvHelper.Configuration;

namespace BookDB.Logic.Import;

/// <summary>
/// Reads every file of a backup against <see cref="ReaderwareColumnCatalogue"/>: a column the catalogue does not know
/// is named once, and a value other than its default in an unmapped column is named with the row it is on, a book's
/// title where the row belongs to a book. A malformed record is named here for every file, as this is the one pass
/// that reads every field of each.
/// </summary>
internal sealed class ReaderwareColumnCheck
{
    internal const int LongestValueShown = 80;

    // The columns that place a row of these files. The parser leaves out a row whose key does not read, as nothing
    // says where it belongs, so the row is named here, where its book can be found.
    internal static readonly IReadOnlyDictionary<string, string[]> KeyColumns = new Dictionary<string, string[]>(
        ImportLookupCache.ListFileNames.Select(file => KeyValuePair.Create(file, new[] { "ROWKEY" })), StringComparer.Ordinal)
    {
        [ReaderwareColumnCatalogue.ContributorFile] = ["ROWKEY"],
        [ReaderwareColumnCatalogue.FullImageFile] = ["ROW_ID", "IMAGE_INDEX"],
        [ReaderwareColumnCatalogue.ThumbnailImageFile] = ["ROW_ID", "IMAGE_INDEX"],
        [ReaderwareColumnCatalogue.VolumeFile] = ["ROWKEY", "BOOK_ID", "VOL_NUMBER"],
        [ReaderwareColumnCatalogue.ChapterFile] = ["ROWKEY", "VOL_ID", "CHP_NUMBER"],
        [ReaderwareColumnCatalogue.BorrowerFile] = ["BRWR_ROWKEY"],
        [ReaderwareColumnCatalogue.LoanFile] = ["LN_ROWKEY", "LN_ITEM_ROWKEY", "LN_BRWR_ROWKEY"],
    };

    internal static bool TryReadKey(string? text, out int key) =>
        int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out key);

    private readonly string _folder;
    private readonly IReadOnlyDictionary<int, string> _bookTitles;
    private readonly IReadOnlyDictionary<int, int> _volumeBooks;
    private readonly List<ImportMessage> _warnings;
    private readonly Dictionary<string, HashSet<string>> _openLoanDates = new(StringComparer.Ordinal);

    private ReaderwareColumnCheck(
        string folder,
        IReadOnlyDictionary<int, string> bookTitles,
        IReadOnlyDictionary<int, int> volumeBooks,
        List<ImportMessage> warnings)
    {
        _folder = folder;
        _bookTitles = bookTitles;
        _volumeBooks = volumeBooks;
        _warnings = warnings;
    }

    public static void Run(
        string folder,
        IReadOnlyList<ParsedBook> books,
        IReadOnlyList<ParsedVolume> volumes,
        List<ImportMessage> warnings)
    {
        var bookTitles = books.GroupBy(book => book.RowKey).ToDictionary(group => group.Key, group => group.First().Title);
        var volumeBooks = volumes.GroupBy(volume => volume.VolumeRowKey).ToDictionary(group => group.Key, group => group.First().BookRowKey);
        var check = new ReaderwareColumnCheck(folder, bookTitles, volumeBooks, warnings);
        check.ReadOpenLoans();
        foreach (var (file, columns) in ReaderwareColumnCatalogue.Files)
            check.CheckFile(file, columns);
    }

    private void ReadOpenLoans() =>
        ReadFile(ReaderwareColumnCatalogue.LoanFile, onHeader: _ => { }, onRow: row =>
        {
            if (row.Value("LN_IN_DATE").Length > 0) return;
            var book = row.Value("LN_ITEM_ROWKEY");
            if (!_openLoanDates.TryGetValue(book, out var dates))
                _openLoanDates[book] = dates = new HashSet<string>(StringComparer.Ordinal);
            dates.Add(row.Value("LN_OUT_DATE"));
        });

    private void CheckFile(string file, IReadOnlyList<ReaderwareColumn> columns)
    {
        var known = columns.ToDictionary(column => column.Name, StringComparer.Ordinal);
        var keys = KeyColumns.TryGetValue(file, out var keyColumns) ? keyColumns : [];
        List<ReaderwareColumn> unmapped = [];
        var malformedRow = 0;
        ReadFile(file,
            onBadData: bad =>
            {
                // Called for each bad field: a record is named once.
                if (bad.Context.Parser is not { } parser || parser.Row == malformedRow) return;
                malformedRow = parser.Row;
                _warnings.Add(new ImportMessage(ImportMessageKind.BadCsvData, Field: file, Value: Shown(bad.RawRecord.TrimEnd())));
            },
            onHeader: header =>
            {
                foreach (var name in header.Where(name => !known.ContainsKey(name)))
                    _warnings.Add(new ImportMessage(ImportMessageKind.UnknownColumn, Field: FieldName(file, name)));
                unmapped = columns
                    .Where(column => column.Use == ReaderwareColumnUse.Unmapped && header.Contains(column.Name))
                    .ToList();
            },
            onRow: row =>
            {
                foreach (var key in keys)
                {
                    var value = row.Value(key);
                    if (TryReadKey(value, out _)) continue;
                    _warnings.Add(new ImportMessage(
                        ImportMessageKind.UnreadableValue, Book: Describe(file, row), Field: FieldName(file, key), Value: Shown(value)));
                }
                foreach (var column in unmapped)
                {
                    var value = row.Value(column.Name);
                    if (IsDefault(file, column, value, row)) continue;
                    _warnings.Add(new ImportMessage(
                        ImportMessageKind.UnmappedValue, Book: Describe(file, row), Field: FieldName(file, column.Name), Value: Shown(value)));
                }
            });
    }

    private static string Shown(string value) => value.Length > LongestValueShown ? value[..LongestValueShown] : value;

    private bool IsDefault(string file, ReaderwareColumn column, string value, Row row)
    {
        if (column.IsListedDefault(value)) return true;
        return column.DefaultRule switch
        {
            ReaderwareDefaultRule.SameAsLoanedBook => value == row.Value("LN_ITEM_ROWKEY"),
            ReaderwareDefaultRule.OpenLoanState =>
                file == ReaderwareColumnCatalogue.BookFile
                && _openLoanDates.TryGetValue(row.Value("ROWKEY"), out var dates)
                && (column.Name == "FILLER1" ? value == "1" : dates.Contains(value)),
            _ => false,
        };
    }

    // The book's title for the rows that belong to a book, a name for a person, a borrower or a list entry, and
    // the row key when neither is there.
    private string Describe(string file, Row row)
    {
        string? named = file switch
        {
            ReaderwareColumnCatalogue.BookFile => row.Value("TITLE"),
            ReaderwareColumnCatalogue.VolumeFile => BookTitle(row.Value("BOOK_ID")),
            ReaderwareColumnCatalogue.ChapterFile =>
                TryReadKey(row.Value("VOL_ID"), out var volume) && _volumeBooks.TryGetValue(volume, out var book)
                    ? BookTitle(book.ToString(CultureInfo.InvariantCulture))
                    : null,
            ReaderwareColumnCatalogue.FullImageFile or ReaderwareColumnCatalogue.ThumbnailImageFile => BookTitle(row.Value("ROW_ID")),
            ReaderwareColumnCatalogue.LoanFile => BookTitle(row.Value("LN_ITEM_ROWKEY")),
            ReaderwareColumnCatalogue.ContributorFile => row.Value("NAME"),
            ReaderwareColumnCatalogue.BorrowerFile => $"{row.Value("BRWR_FNAME")} {row.Value("BRWR_LNAME")}".Trim(),
            _ => row.Value("LISTITEM"),
        };
        return string.IsNullOrEmpty(named) ? row.Key : named;
    }

    private string? BookTitle(string rowKey) =>
        TryReadKey(rowKey, out var key) && _bookTitles.TryGetValue(key, out var title) ? title : null;

    // The book file's columns are what a reader knows Readerware's fields by; every other file's share names with
    // it (USER1, FILLER1), so they carry their file.
    internal static string FieldName(string file, string column) =>
        file == ReaderwareColumnCatalogue.BookFile ? column : $"{file}.{column}";

    private void ReadFile(string file, Action<string[]> onHeader, Action<Row> onRow, BadDataFound? onBadData = null)
    {
        var path = Path.Combine(_folder, file);
        if (!File.Exists(path) || new FileInfo(path).Length == 0) return;

        using var reader = new StreamReader(path, Encoding.BigEndianUnicode);
        using var csv = new CsvReader(reader, new CsvConfiguration(CultureInfo.InvariantCulture)
        {
            MissingFieldFound = null,
            BadDataFound = onBadData,
        });
        if (!csv.Read()) return;
        csv.ReadHeader();
        var header = csv.HeaderRecord ?? [];
        onHeader(header);
        var indexes = header.Select((name, index) => (name, index))
            .GroupBy(pair => pair.name, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First().index, StringComparer.Ordinal);
        while (csv.Read())
            onRow(new Row(indexes, csv.Parser.Record ?? []));
    }

    private sealed record Row(IReadOnlyDictionary<string, int> Indexes, string[] Fields)
    {
        public string Value(string column) =>
            Indexes.TryGetValue(column, out var index) && index < Fields.Length ? Fields[index].Trim() : string.Empty;

        public string Key => Fields.Length > 0 ? Fields[0].Trim() : string.Empty;
    }
}
