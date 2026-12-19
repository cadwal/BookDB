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

/// <summary>
/// A key of a book or chapter that names no row of its list is named, with the book, the field and the key, and so is a
/// row of a list whose own key does not read.
/// </summary>
public sealed class ReaderwareMissingKeyParserTests : IDisposable
{
    private readonly List<string> _tempDirectories = [];

    public void Dispose()
    {
        foreach (var directory in _tempDirectories.Where(Directory.Exists))
            Directory.Delete(directory, recursive: true);
    }

    private static void WriteUtf16(string folder, string fileName, string content) =>
        File.WriteAllBytes(Path.Combine(folder, fileName), Encoding.BigEndianUnicode.GetBytes(content));

    private static string Table(string file, IReadOnlyDictionary<string, string> values)
    {
        var columns = ReaderwareColumnCatalogue.Files[file].Select(column => column.Name).ToList();
        var writer = new StringWriter();
        using var csv = new CsvWriter(writer, CultureInfo.InvariantCulture);
        foreach (var column in columns) csv.WriteField(column);
        csv.NextRecord();
        foreach (var column in columns) csv.WriteField(values.TryGetValue(column, out var value) ? value : "");
        csv.NextRecord();
        csv.Flush();
        return writer.ToString();
    }

    // One book titled "Odd Keys" (row 7) with a volume and a chapter, in a backup whose CONTRIBUTOR and MY_RATING_LIST
    // each hold only row 1.
    private string Backup(IReadOnlyDictionary<string, string> book, IReadOnlyDictionary<string, string> chapter, string bookTitle = "Odd Keys")
    {
        var folder = Path.Combine(TestTemp.Root, $"rw_keys_{Guid.NewGuid():N}");
        Directory.CreateDirectory(folder);
        _tempDirectories.Add(folder);
        File.WriteAllText(Path.Combine(folder, "DBCATALOG40"), "");
        WriteUtf16(folder, "CONTRIBUTOR", "ROWKEY,NAME,SORT_NAME\r\n1,Ann Author,\"Author, Ann\"\r\n");
        WriteUtf16(folder, "MY_RATING_LIST", "ROWKEY,LISTITEM\r\n1,Good\r\n");
        WriteUtf16(folder, ReaderwareColumnCatalogue.BookFile,
            Table(ReaderwareColumnCatalogue.BookFile, new Dictionary<string, string> { ["ROWKEY"] = "7", ["TITLE"] = bookTitle }.Concat(book).ToDictionary()));
        WriteUtf16(folder, ReaderwareColumnCatalogue.VolumeFile,
            Table(ReaderwareColumnCatalogue.VolumeFile, new Dictionary<string, string> { ["ROWKEY"] = "70", ["BOOK_ID"] = "7", ["VOL_NUMBER"] = "1" }));
        WriteUtf16(folder, ReaderwareColumnCatalogue.ChapterFile,
            Table(ReaderwareColumnCatalogue.ChapterFile, new Dictionary<string, string> { ["ROWKEY"] = "700", ["VOL_ID"] = "70", ["CHP_NUMBER"] = "1" }.Concat(chapter).ToDictionary()));
        return folder;
    }

    private static readonly IReadOnlyDictionary<string, string> NoChange = new Dictionary<string, string>();

    private static Task<ParsedBackup> ParseAsync(string folder) =>
        new ReaderwareBackupParser().ParseAsync(folder, TestContext.Current.CancellationToken);

    [Theory]
    [InlineData("AUTHOR")]
    [InlineData("AUTHOR3")]
    [InlineData("ILLUSTRATOR")]
    [InlineData("TRANSLATOR")]
    [InlineData("EDITOR")]
    [InlineData("MY_RATING")]
    [InlineData("PUBLISHER")]
    [InlineData("PUB_PLACE")]
    [InlineData("EDITION")]
    [InlineData("CONTENT_LANGUAGE")]
    [InlineData("READING_LEVEL")]
    [InlineData("FORMAT")]
    [InlineData("SERIES")]
    [InlineData("ITEM_CONDITION")]
    [InlineData("COVER_CONDITION")]
    [InlineData("CATEGORY1")]
    [InlineData("CATEGORY2")]
    [InlineData("CATEGORY3")]
    [InlineData("LOCATION")]
    [InlineData("OWNER")]
    [InlineData("STATUS")]
    [InlineData("SOURCE")]
    [InlineData("PURCHASE_PLACE")]
    public async Task ABooksKeyThatNamesNoRow_IsNamedWithItsBookFieldAndKey(string column)
    {
        var backup = await ParseAsync(Backup(new Dictionary<string, string> { [column] = "99" }, NoChange));

        Assert.Equal(
            new ImportMessage(ImportMessageKind.KeyNamesNothing, Book: "Odd Keys", Field: column, Value: "99"),
            Assert.Single(backup.Warnings, warning => warning.Kind == ImportMessageKind.KeyNamesNothing));
        var book = Assert.Single(backup.Books);
        Assert.Empty(book.ResolvedContributors);
        Assert.Null(book.RatingName);
    }

    [Fact]
    public async Task ASignedKeyThatNamesNoRow_StillMeansSigned_SoItIsNotNamed()
    {
        var backup = await ParseAsync(Backup(new Dictionary<string, string> { ["SIGNED"] = "99" }, NoChange));

        Assert.True(Assert.Single(backup.Books).Signed);
        Assert.Empty(backup.Warnings);
    }

    [Theory]
    [InlineData("")]
    [InlineData("x1")]
    public async Task AListRowWhoseKeyDoesNotRead_IsNamedByItsEntry(string key)
    {
        var folder = Backup(NoChange, NoChange);
        WriteUtf16(folder, "PUBLISHER_LIST", $"ROWKEY,LISTITEM\r\n{key},Lost Press\r\n2,Kept Press\r\n");

        Assert.Equal(
            new ImportMessage(ImportMessageKind.UnreadableValue, Book: "Lost Press", Field: "PUBLISHER_LIST.ROWKEY", Value: key),
            Assert.Single((await ParseAsync(folder)).Warnings));
    }

    [Theory]
    [InlineData("", "\"Author, Ann\"", "Author, Ann")]
    [InlineData(" ", "Cher", "Cher")]
    [InlineData("Ann Author", "", "Ann Author")]
    public async Task APersonWithOnlyOneOfTheTwoNames_ComesAcrossByThatOne(string name, string sortName, string expected)
    {
        var folder = Backup(new Dictionary<string, string> { ["AUTHOR"] = "5" }, new Dictionary<string, string> { ["CHP_AUTHOR"] = "5" });
        WriteUtf16(folder, "CONTRIBUTOR", $"ROWKEY,NAME,SORT_NAME\r\n5,{name},{sortName}\r\n");

        var backup = await ParseAsync(folder);

        Assert.Equal([("Author", expected, expected)], Assert.Single(backup.Books).ResolvedContributors);
        Assert.Equal([new ParsedChapterPerson("Author", expected)], Assert.Single(backup.Chapters).People);
        Assert.Empty(backup.Warnings);
    }

    [Fact]
    public async Task APersonWithNeitherName_IsNoPerson()
    {
        var folder = Backup(new Dictionary<string, string> { ["AUTHOR"] = "5" }, new Dictionary<string, string> { ["CHP_AUTHOR"] = "5" });
        WriteUtf16(folder, "CONTRIBUTOR", "ROWKEY,NAME,SORT_NAME\r\n5,,\r\n");

        var backup = await ParseAsync(folder);

        Assert.Empty(Assert.Single(backup.Books).ResolvedContributors);
        Assert.False(Assert.Single(backup.Chapters).IsReal);
    }

    [Fact]
    public async Task AnUntitledBooksKey_IsNamedByTheBooksRowKey()
    {
        var backup = await ParseAsync(Backup(new Dictionary<string, string> { ["AUTHOR"] = "99" }, NoChange, bookTitle: ""));

        Assert.Equal(
            new ImportMessage(ImportMessageKind.KeyNamesNothing, Book: "7", Field: "AUTHOR", Value: "99"),
            Assert.Single(backup.Warnings, warning => warning.Kind == ImportMessageKind.KeyNamesNothing));
    }

    [Fact]
    public async Task ABooksKeysThatNameARow_AreNotNamed()
    {
        var backup = await ParseAsync(Backup(new Dictionary<string, string> { ["AUTHOR"] = "1", ["MY_RATING"] = "1", ["EDITOR"] = "-1" }, NoChange));

        Assert.DoesNotContain(backup.Warnings, warning => warning.Kind == ImportMessageKind.KeyNamesNothing);
        var book = Assert.Single(backup.Books);
        Assert.Equal("Good", book.RatingName);
        Assert.Equal([("Author", "Ann Author", "Author, Ann")], book.ResolvedContributors);
    }

    [Theory]
    [InlineData("CHP_AUTHOR")]
    [InlineData("CHP_ILLUSTRATOR")]
    [InlineData("CHP_TRANSLATOR")]
    [InlineData("CHP_EDITOR")]
    [InlineData("CHP_MY_RATING")]
    public async Task AChaptersKeyThatNamesNoRow_IsNamedWithItsBookFieldAndKey(string column)
    {
        var backup = await ParseAsync(Backup(NoChange, new Dictionary<string, string> { [column] = "99" }));

        Assert.Equal(
            new ImportMessage(ImportMessageKind.KeyNamesNothing, Book: "Odd Keys", Field: $"{ReaderwareColumnCatalogue.ChapterFile}.{column}", Value: "99"),
            Assert.Single(backup.Warnings, warning => warning.Kind == ImportMessageKind.KeyNamesNothing));
    }

    [Theory]
    [InlineData("CHP_AUTHOR")]
    [InlineData("CHP_MY_RATING")]
    public async Task AChapterWhoseOnlyContentIsSuchAKey_IsStillNotReal_AndIsNamed(string column)
    {
        var backup = await ParseAsync(Backup(NoChange, new Dictionary<string, string> { [column] = "99" }));

        Assert.False(Assert.Single(backup.Chapters).IsReal);
        Assert.Single(backup.Warnings, warning => warning.Kind == ImportMessageKind.KeyNamesNothing);
    }

    [Fact]
    public async Task AChapterWithAKeyThatNamesNoRowBesideRealContent_KeepsTheContent_AndIsNamed()
    {
        var backup = await ParseAsync(Backup(NoChange, new Dictionary<string, string> { ["CHP_TITLE"] = "One", ["CHP_AUTHOR"] = "1", ["CHP_EDITOR"] = "99" }));

        var chapter = Assert.Single(backup.Chapters);
        Assert.True(chapter.IsReal);
        Assert.Equal([new ParsedChapterPerson("Author", "Ann Author")], chapter.People);
        Assert.Single(backup.Warnings, warning => warning.Kind == ImportMessageKind.KeyNamesNothing);
    }

    [Fact]
    public async Task AChaptersKeysThatNameARow_AreNotNamed()
    {
        var backup = await ParseAsync(Backup(NoChange, new Dictionary<string, string> { ["CHP_AUTHOR"] = "1", ["CHP_MY_RATING"] = "1", ["CHP_EDITOR"] = "-1" }));

        Assert.DoesNotContain(backup.Warnings, warning => warning.Kind == ImportMessageKind.KeyNamesNothing);
        Assert.Equal("Good", Assert.Single(backup.Chapters).RatingName);
    }
}
