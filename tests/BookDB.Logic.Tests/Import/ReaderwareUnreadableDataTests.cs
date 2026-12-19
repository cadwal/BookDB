using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using BookDB.Logic.Import;
using BookDB.TestSupport;
using CsvHelper;
using Xunit;

namespace BookDB.Logic.Tests.Import;

/// <summary>What a backup holds and the import cannot read is named, in every file: a number, a yes or no, a record, a whole row.</summary>
public sealed class ReaderwareUnreadableDataTests : IDisposable
{
    private readonly string _folder = Path.Combine(TestTemp.Root, $"rw_unreadable_{Guid.NewGuid():N}");

    public ReaderwareUnreadableDataTests()
    {
        Directory.CreateDirectory(_folder);
        Write(ReaderwareColumnCatalogue.VersionFile, "");
        WriteBook();
    }

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private void Write(string file, string content) =>
        File.WriteAllBytes(Path.Combine(_folder, file), Encoding.BigEndianUnicode.GetBytes(content));

    private void WriteBook(params (string Column, string Text)[] values)
    {
        var cells = ReaderwareTestRows.Cells(rowKey: 7, title: "Odd Data");
        foreach (var (column, text) in values)
            cells[ReaderwareTestRows.Index(column)] = text.Contains(',') ? $"\"{text}\"" : text;
        Write(ReaderwareColumnCatalogue.BookFile, $"{ReaderwareTestRows.Header}\r\n{string.Join(",", cells)}\r\n");
    }

    private Task<ParsedBackup> ParseAsync() =>
        new ReaderwareBackupParser().ParseAsync(_folder, TestContext.Current.CancellationToken);

    [Theory]
    [InlineData("12,50")]
    [InlineData("1,250.00")]
    [InlineData("(5.00)")]
    [InlineData("1e3")]
    public async Task APriceWrittenInAnotherForm_IsNamed_NotReadAsAnotherAmount(string text)
    {
        WriteBook(("PURCHASE_PRICE", text));

        var backup = await ParseAsync();

        Assert.Null(Assert.Single(backup.Books).PurchasePrice);
        Assert.Equal(
            new ImportMessage(ImportMessageKind.UnreadableValue, Book: "Odd Data", Field: "PURCHASE_PRICE", Value: text),
            Assert.Single(backup.Warnings));
    }

    [Theory]
    [InlineData("true", true)]
    [InlineData(" TRUE ", true)]
    [InlineData("false", false)]
    [InlineData(" False", false)]
    [InlineData("", false)]
    public async Task AYesOrNo_IsReadWhateverItsCaseAndSpaces(string text, bool expected)
    {
        WriteBook(("FAVORITE", text), ("OUT_OF_PRINT", text), ("BUYER_WAITING", text));
        WriteChapter(text);

        var backup = await ParseAsync();

        var book = Assert.Single(backup.Books);
        Assert.Equal((expected, expected, expected), (book.Favorite, book.OutOfPrint, book.BuyerWaiting));
        Assert.Equal(expected, Assert.Single(backup.Chapters).Favorite);
        Assert.Empty(backup.Warnings);
    }

    [Theory]
    [InlineData("FAVORITE")]
    [InlineData("OUT_OF_PRINT")]
    [InlineData("BUYER_WAITING")]
    public async Task ABooksYesOrNoThatIsNeither_IsNamed(string column)
    {
        WriteBook((column, "1"));

        Assert.Equal(
            new ImportMessage(ImportMessageKind.UnreadableValue, Book: "Odd Data", Field: column, Value: "1"),
            Assert.Single((await ParseAsync()).Warnings));
    }

    [Fact]
    public async Task AChaptersYesOrNoThatIsNeither_IsNamedWithItsBook()
    {
        WriteChapter("maybe");

        Assert.Equal(
            new ImportMessage(
                ImportMessageKind.UnreadableValue, Book: "Odd Data", Field: "READERWARE_CHAPTERS.CHP_FAVORITE", Value: "maybe"),
            Assert.Single((await ParseAsync()).Warnings));
    }

    private void WriteChapter(string favorite)
    {
        Write(ReaderwareColumnCatalogue.VolumeFile, "ROWKEY,BOOK_ID,VOL_NUMBER,VOL_TITLE\r\n70,7,1,\r\n");
        Write(ReaderwareColumnCatalogue.ChapterFile, $"ROWKEY,VOL_ID,CHP_NUMBER,CHP_FAVORITE\r\n700,70,1,{favorite}\r\n");
    }

    public static TheoryData<string, string, string> StrayQuotes => new()
    {
        { ReaderwareColumnCatalogue.ContributorFile, "ROWKEY,NAME,SORT_NAME", "1,Ann \"Nan\" Author,Author" },
        { ReaderwareColumnCatalogue.BorrowerFile, "BRWR_ROWKEY,BRWR_FNAME,BRWR_ADDR1,BRWR_ADDR2", "1,Ann,The \"Old\" Mill,By \"the\" river" },
        { ReaderwareColumnCatalogue.ChapterFile, "ROWKEY,VOL_ID,CHP_NUMBER,CHP_COMMENTS", "700,70,1,Says \"no\" twice" },
        { ReaderwareColumnCatalogue.VolumeFile, "ROWKEY,BOOK_ID,VOL_NUMBER,VOL_TITLE", "70,7,1,The \"first\" one" },
        { ReaderwareColumnCatalogue.LoanFile, "LN_ROWKEY,LN_ITEM_ROWKEY,LN_BRWR_ROWKEY,LN_OUT_DATE,LN_USER1", "1,7,1,2026-01-02,\"\"x" },
        { "PUBLISHER_LIST", "ROWKEY,LISTITEM", "1,The \"Press\"" },
    };

    [Theory]
    [MemberData(nameof(StrayQuotes))]
    public async Task AStrayQuote_IsNamedOncePerRecord_WithItsFile(string file, string header, string record)
    {
        Write(file, $"{header}\r\n{record}\r\n");

        Assert.Equal(
            new ImportMessage(ImportMessageKind.BadCsvData, Field: file, Value: record),
            Assert.Single((await ParseAsync()).Warnings, warning => warning.Kind == ImportMessageKind.BadCsvData));
    }

    [Fact]
    public async Task AQuoteThatNeverCloses_IsNamed_AsItTakesTheRowsAfterItWithIt()
    {
        Write("PUBLISHER_LIST", "ROWKEY,LISTITEM\r\n1,\"Open\r\n2,Lost\r\n3,Lost too\r\n");

        var warning = Assert.Single((await ParseAsync()).Warnings);

        Assert.Equal((ImportMessageKind.BadCsvData, "PUBLISHER_LIST"), (warning.Kind, warning.Field));
        Assert.StartsWith("1,\"Open", warning.Value);
    }

    [Fact]
    public async Task AStrayQuoteInTheBookFile_IsNamedOncePerRecord_ByItsStart()
    {
        WriteBook(("KEYWORDS", "a \"b\" c"), ("BARCODE", "x\"y"));

        var warning = Assert.Single((await ParseAsync()).Warnings);

        Assert.Equal((ImportMessageKind.BadCsvData, ReaderwareColumnCatalogue.BookFile), (warning.Kind, warning.Field));
        Assert.StartsWith("7,Odd Data,", warning.Value);
        Assert.Equal(80, warning.Value!.Length);
    }

    [Fact]
    public void ASkippedRow_IsNamedByItsTitleAndItsRowInTheFile()
    {
        using var csv = new CsvReader(
            new StringReader("ROWKEY,TITLE\r\n7,\"Two\r\nlines\"\r\n8,The Second\r\n9,\r\n"), CultureInfo.InvariantCulture);
        csv.Read();
        csv.ReadHeader();
        var messages = new List<ImportMessage>();
        while (csv.Read())
            messages.Add(ReaderwareBackupParser.RowSkipped(csv));

        Assert.Equal(
            [("Two\r\nlines", "2"), ("The Second", "3"), ("9", "4")],
            messages.Select(message => (message.Book, message.Value)));
        Assert.All(messages, message => Assert.Equal(ImportMessageKind.RowSkipped, message.Kind));
    }
}
