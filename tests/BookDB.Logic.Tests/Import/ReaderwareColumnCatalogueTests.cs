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
using CsvHelper.Configuration;
using Xunit;

namespace BookDB.Logic.Tests.Import;

/// <summary>
/// The column catalogue against a real Readerware backup cut down (<c>TestData/ReaderwareLoans</c>): every column is
/// known, and only a value BookDB keeps no place for is named.
/// </summary>
public sealed class ReaderwareColumnCatalogueTests : IDisposable
{
    private const string ModelledBook = "Modelled book with every field";

    private static readonly string FixtureFolder = Path.Combine(AppContext.BaseDirectory, "TestData", "ReaderwareLoans");

    private readonly List<string> _tempDirectories = [];

    public void Dispose()
    {
        foreach (var directory in _tempDirectories.Where(Directory.Exists))
            Directory.Delete(directory, recursive: true);
    }

    [Fact]
    public void TheCatalogue_ListsEveryColumnOfTheFixture_InReaderwaresOrder()
    {
        foreach (var (file, columns) in ReaderwareColumnCatalogue.Files)
        {
            var path = Path.Combine(FixtureFolder, file);
            Assert.True(File.Exists(path), $"The fixture has no {file}");
            Assert.Equal(ReadHeader(path), columns.Select(column => column.Name));
        }
    }

    [Fact]
    public void TheLiveDatabaseExport_WritesExactlyTheFilesTheCatalogueChecks()
    {
        Assert.Equal(
            ReaderwareColumnCatalogue.Files.Keys.Order(StringComparer.Ordinal),
            ReaderwareDbExportService.TargetTables.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void TheCatalogue_NamesEachColumnOncePerFile()
    {
        foreach (var (file, columns) in ReaderwareColumnCatalogue.Files)
            Assert.True(columns.Select(column => column.Name).Distinct(StringComparer.Ordinal).Count() == columns.Count,
                $"{file} lists a column twice");
    }

    [Fact]
    public async Task TheFixture_NamesItsModelledUserFieldsInventoryAndFillers_AndNothingElse()
    {
        var backup = await new ReaderwareBackupParser().ParseAsync(FixtureFolder, TestContext.Current.CancellationToken);

        Assert.Equal(
            new[]
            {
                (ModelledBook, "INVENTORY", "3"),
                (ModelledBook, "USER1", "First user field"),
                (ModelledBook, "USERL1", "1"),
                (ModelledBook, "FILLER3", "Filler text"),
                (ModelledBook, "READERWARE_CHAPTERS.CHP_USER1", "Chapter user field"),
            }.OrderBy(entry => entry.Item2, StringComparer.Ordinal),
            backup.Warnings
                .Select(warning => (warning.Book!, warning.Field!, warning.Value!))
                .OrderBy(entry => entry.Item2, StringComparer.Ordinal));
        Assert.All(backup.Warnings, warning => Assert.Equal(ImportMessageKind.UnmappedValue, warning.Kind));
    }

    [Fact]
    public async Task ALentBooksLoanState_IsNamed_WhenLoansDoesNotHoldTheLoan()
    {
        var folder = CopyOfFixture();
        File.Delete(Path.Combine(folder, ReaderwareColumnCatalogue.LoanFile));

        var backup = await new ReaderwareBackupParser().ParseAsync(folder, TestContext.Current.CancellationToken);

        var loanState = backup.Warnings
            .Where(warning => warning.Field is "FILLER1" or "FILLER2")
            .Select(warning => (warning.Field, warning.Value))
            .ToList();
        Assert.Equal(4, loanState.Count);
        Assert.Equal(2, loanState.Count(entry => entry == ("FILLER1", "1")));
        Assert.Equal(2, loanState.Count(entry => entry == ("FILLER2", "2026-10-08")));
    }

    [Fact]
    public async Task ALoanOfAnotherCopy_IsNamedWithItsBook()
    {
        var folder = CopyOfFixture();
        WriteFile(folder, ReaderwareColumnCatalogue.LoanFile, new Dictionary<string, string>
        {
            ["LN_ROWKEY"] = "1", ["LN_ITEM_ROWKEY"] = "113", ["LN_BRWR_ROWKEY"] = "2", ["LN_ITEM_COPY_ID"] = "7",
            ["LN_STATUS"] = "0", ["LN_OUT_DATE"] = "2026-10-08",
        });

        var backup = await new ReaderwareBackupParser().ParseAsync(folder, TestContext.Current.CancellationToken);

        var warning = Assert.Single(backup.Warnings, warning => warning.Field == "LOANS.LN_ITEM_COPY_ID");
        Assert.Equal("91:ans historiska äventyr", warning.Book);
        Assert.Equal("7", warning.Value);
    }

    [Fact]
    public async Task AColumnTheCatalogueDoesNotKnow_IsNamedOnce_EvenInAFileWithNoRows()
    {
        var folder = CopyOfFixture();
        AddColumn(folder, ReaderwareColumnCatalogue.FullImageFile, "IMAGE_CAPTION");
        AddColumn(folder, ReaderwareColumnCatalogue.BorrowerFile, "BRWR_NICKNAME");

        var backup = await new ReaderwareBackupParser().ParseAsync(folder, TestContext.Current.CancellationToken);

        var unknown = backup.Warnings.Where(warning => warning.Kind == ImportMessageKind.UnknownColumn)
            .Select(warning => warning.Field).Order(StringComparer.Ordinal);
        Assert.Equal(["BORROWER.BRWR_NICKNAME", "FULL_IMAGES.IMAGE_CAPTION"], unknown);
    }

    [Fact]
    public async Task ReaderwaresDefaults_AreNotNamed()
    {
        var folder = CopyOfFixture();
        WriteFile(folder, ReaderwareColumnCatalogue.BookFile, new Dictionary<string, string>
        {
            ["ROWKEY"] = "1", ["TITLE"] = "Defaults", ["INVENTORY"] = "0.00", ["USERL1"] = "-1", ["USERL10"] = "-1",
            ["FILLER1"] = "0", ["USER1"] = "  ",
        });
        WriteFile(folder, ReaderwareColumnCatalogue.ContributorFile, new Dictionary<string, string>
        {
            ["ROWKEY"] = "1", ["NAME"] = "Astrid Exempel", ["ROLE1"] = "4", ["FAVORITE"] = "false", ["FILLER1"] = "false",
        });
        WriteFile(folder, ReaderwareColumnCatalogue.BorrowerFile, new Dictionary<string, string>
        {
            ["BRWR_ROWKEY"] = "1", ["BRWR_PATRON_TYPE"] = "-1", ["BRWR_READING_LEVEL"] = "-1", ["BRWR_LEXILE_LEVEL"] = "0",
        });
        WriteFile(folder, ReaderwareColumnCatalogue.LoanFile, new Dictionary<string, string>
        {
            ["LN_ROWKEY"] = "1", ["LN_ITEM_ROWKEY"] = "1", ["LN_BRWR_ROWKEY"] = "1", ["LN_ITEM_COPY_ID"] = "1",
            ["LN_STATUS"] = "0",
        });
        File.Delete(Path.Combine(folder, ReaderwareColumnCatalogue.ChapterFile));

        var backup = await new ReaderwareBackupParser().ParseAsync(folder, TestContext.Current.CancellationToken);

        Assert.Empty(backup.Warnings);
    }

    [Fact]
    public async Task APersonsValue_IsNamedByThePerson_AndALongValueIsCut()
    {
        var folder = CopyOfFixture();
        var bio = new string('x', 200);
        WriteFile(folder, ReaderwareColumnCatalogue.ContributorFile, new Dictionary<string, string>
        {
            ["ROWKEY"] = "15", ["NAME"] = "Astrid Exempel", ["BIO"] = bio,
        });

        var backup = await new ReaderwareBackupParser().ParseAsync(folder, TestContext.Current.CancellationToken);

        var warning = Assert.Single(backup.Warnings, warning => warning.Field == "CONTRIBUTOR.BIO");
        Assert.Equal("Astrid Exempel", warning.Book);
        Assert.Equal(bio[..80], warning.Value);
    }

    [Theory]
    [InlineData("VOL_NUMBER", "first", "91:ans historiska äventyr")]
    [InlineData("BOOK_ID", "113a", "7")]
    [InlineData("ROWKEY", "", "91:ans historiska äventyr")]
    public async Task AVolumeWithAnUnreadableKey_IsLeftOutAndNamed(string column, string text, string book)
    {
        var folder = CopyOfFixture();
        var values = new Dictionary<string, string> { ["ROWKEY"] = "7", ["BOOK_ID"] = "113", ["VOL_NUMBER"] = "1" };
        values[column] = text;
        WriteFile(folder, ReaderwareColumnCatalogue.VolumeFile, values);
        File.Delete(Path.Combine(folder, ReaderwareColumnCatalogue.ChapterFile));

        var backup = await new ReaderwareBackupParser().ParseAsync(folder, TestContext.Current.CancellationToken);

        Assert.Empty(backup.Volumes);
        Assert.Equal(
            new ImportMessage(ImportMessageKind.UnreadableValue, Book: book, Field: "READERWARE_VOLUMES." + column, Value: text),
            Assert.Single(backup.Warnings, warning => warning.Kind == ImportMessageKind.UnreadableValue));
    }

    [Theory]
    [InlineData("CHP_NUMBER", "1b", "91:ans historiska äventyr")]
    [InlineData("VOL_ID", "one", "5")]
    public async Task AChapterWithAnUnreadableKey_IsLeftOutAndNamedByItsBook(string column, string text, string book)
    {
        var folder = CopyOfFixture();
        WriteFile(folder, ReaderwareColumnCatalogue.VolumeFile, new Dictionary<string, string>
        {
            ["ROWKEY"] = "7", ["BOOK_ID"] = "113", ["VOL_NUMBER"] = "1", ["VOL_TITLE"] = "Kept for its title",
        });
        var values = new Dictionary<string, string> { ["ROWKEY"] = "5", ["VOL_ID"] = "7", ["CHP_NUMBER"] = "1" };
        values[column] = text;
        WriteFile(folder, ReaderwareColumnCatalogue.ChapterFile, values);

        var backup = await new ReaderwareBackupParser().ParseAsync(folder, TestContext.Current.CancellationToken);

        Assert.Empty(backup.Chapters);
        Assert.Equal(
            new ImportMessage(ImportMessageKind.UnreadableValue, Book: book, Field: "READERWARE_CHAPTERS." + column, Value: text),
            Assert.Single(backup.Warnings, warning => warning.Kind == ImportMessageKind.UnreadableValue));
    }

    [Theory]
    [InlineData(ReaderwareColumnCatalogue.FullImageFile, "IMAGE_INDEX", "front", "91:ans historiska äventyr")]
    [InlineData(ReaderwareColumnCatalogue.ThumbnailImageFile, "ROW_ID", "11 3", "3")]
    public async Task AnImageWithAnUnreadableKey_IsLeftOutAndNamed(string file, string column, string text, string book)
    {
        var folder = CopyOfFixture();
        var values = new Dictionary<string, string>
        {
            ["ROWKEY"] = "3", ["ROW_ID"] = "113", ["IMAGE_INDEX"] = "1", ["IMAGE_DATA"] = "FFD8FFE000104A46",
        };
        values[column] = text;
        WriteFile(folder, file, values);

        var backup = await new ReaderwareBackupParser().ParseAsync(folder, TestContext.Current.CancellationToken);

        var images = file == ReaderwareColumnCatalogue.FullImageFile ? backup.FullImagesByRowKey : backup.ThumbImagesByRowKey;
        Assert.Empty(images);
        Assert.Equal(
            new ImportMessage(ImportMessageKind.UnreadableValue, Book: book, Field: file + "." + column, Value: text),
            Assert.Single(backup.Warnings, warning => warning.Kind == ImportMessageKind.UnreadableValue));
    }

    [Fact]
    public async Task APersonWithAnUnreadableKey_IsNamedByTheirName()
    {
        var folder = CopyOfFixture();
        WriteFile(folder, ReaderwareColumnCatalogue.ContributorFile, new Dictionary<string, string>
        {
            ["ROWKEY"] = "15x", ["NAME"] = "Astrid Exempel",
        });

        var backup = await new ReaderwareBackupParser().ParseAsync(folder, TestContext.Current.CancellationToken);

        Assert.Equal(
            new ImportMessage(ImportMessageKind.UnreadableValue, Book: "Astrid Exempel", Field: "CONTRIBUTOR.ROWKEY", Value: "15x"),
            Assert.Single(backup.Warnings, warning => warning.Kind == ImportMessageKind.UnreadableValue));
    }

    [Fact]
    public async Task TheFixturesBorrowers_AreReadByColumnName_WithEveryField()
    {
        var backup = await new ReaderwareBackupParser().ParseAsync(FixtureFolder, TestContext.Current.CancellationToken);

        Assert.Equal(
            new ParsedBorrower(
                1, "Ylva", "Exempelsson", "12", "Exempelklubben", "Exempelgatan 1", "Lägenhet 2", "Exempelstad", "Exempellän",
                "123 45", "555-0101", "555-0102", "ylva@example.com", "555-0103", 0),
            backup.Borrowers.Single(borrower => borrower.RowKey == 1));
        Assert.Equal(2, backup.Borrowers.Count);
    }

    [Fact]
    public async Task TheFixturesLoans_AreReadWithTheirDatesAsMidnightUtc()
    {
        var backup = await new ReaderwareBackupParser().ParseAsync(FixtureFolder, TestContext.Current.CancellationToken);

        var open = backup.Loans.Single(loan => loan.RowKey == 2);
        Assert.Equal((109, 1, "2"), (open.BookRowKey, open.BorrowerRowKey, open.LoanExternalId));
        Assert.Equal(new DateTime(2026, 10, 8, 0, 0, 0, DateTimeKind.Utc), open.LoanedDate);
        Assert.Equal(DateTimeKind.Utc, open.LoanedDate!.Value.Kind);
        Assert.Equal(new DateTime(2026, 10, 15, 0, 0, 0, DateTimeKind.Utc), open.DueDate);
        Assert.Null(open.ReturnedDate);
        Assert.Equal(new DateTime(2026, 9, 10, 0, 0, 0, DateTimeKind.Utc), backup.Loans.Single(loan => loan.RowKey == 3).ReturnedDate);
    }

    [Fact]
    public async Task TheFixturesBorrowersAndLoans_RaiseNoWarning()
    {
        var backup = await new ReaderwareBackupParser().ParseAsync(FixtureFolder, TestContext.Current.CancellationToken);

        Assert.DoesNotContain(backup.Warnings, warning => warning.Field is not null
            && (warning.Field.StartsWith("BORROWER.", StringComparison.Ordinal) || warning.Field.StartsWith("LOANS.", StringComparison.Ordinal)));
    }

    [Theory]
    [InlineData("7")]
    [InlineData("-1")]
    [InlineData("active")]
    public async Task ABorrowerStatusOutsideZeroAndOne_ComesAcrossActive_AndIsNamed(string status)
    {
        var folder = CopyOfFixture();
        WriteFile(folder, ReaderwareColumnCatalogue.BorrowerFile, new Dictionary<string, string>
        {
            ["BRWR_ROWKEY"] = "4", ["BRWR_FNAME"] = "Astrid", ["BRWR_LNAME"] = "Exempel", ["BRWR_STATUS"] = status,
        });

        var backup = await new ReaderwareBackupParser().ParseAsync(folder, TestContext.Current.CancellationToken);

        Assert.Equal(0, Assert.Single(backup.Borrowers).StatusId);
        Assert.Equal(
            new ImportMessage(ImportMessageKind.BorrowerStatusUnknown, Book: "Astrid Exempel", Value: status),
            Assert.Single(backup.Warnings, warning => warning.Kind == ImportMessageKind.BorrowerStatusUnknown));
    }

    [Fact]
    public async Task AnInactiveBorrower_ComesAcrossInactive_WithNoWarning()
    {
        var folder = CopyOfFixture();
        WriteFile(folder, ReaderwareColumnCatalogue.BorrowerFile, new Dictionary<string, string>
        {
            ["BRWR_ROWKEY"] = "4", ["BRWR_ORG"] = "Exempelklubben", ["BRWR_STATUS"] = "1",
        });

        var backup = await new ReaderwareBackupParser().ParseAsync(folder, TestContext.Current.CancellationToken);

        Assert.Equal(1, Assert.Single(backup.Borrowers).StatusId);
        Assert.DoesNotContain(backup.Warnings, warning => warning.Kind == ImportMessageKind.BorrowerStatusUnknown);
    }

    [Theory]
    [InlineData("LN_OUT_DATE", "2026-13-45")]
    [InlineData("LN_DUE_DATE", "next week")]
    [InlineData("LN_IN_DATE", "returned")]
    public async Task ALoanDateThatDoesNotRead_IsNamedWithItsBook_AndTheLoanStillComesAcross(string column, string text)
    {
        var folder = CopyOfFixture();
        WriteFile(folder, ReaderwareColumnCatalogue.LoanFile, new Dictionary<string, string>
        {
            ["LN_ROWKEY"] = "1", ["LN_ITEM_ROWKEY"] = "113", ["LN_BRWR_ROWKEY"] = "2", ["LN_OUT_DATE"] = "2026-10-08", [column] = text,
        });

        var backup = await new ReaderwareBackupParser().ParseAsync(folder, TestContext.Current.CancellationToken);

        Assert.Single(backup.Loans);
        Assert.Equal(
            new ImportMessage(ImportMessageKind.UnreadableValue, Book: "91:ans historiska äventyr", Field: "LOANS." + column, Value: text),
            Assert.Single(backup.Warnings, warning => warning.Kind == ImportMessageKind.UnreadableValue));
    }

    [Theory]
    [InlineData("BORROWER", "BRWR_ROWKEY", "4x", "")]
    [InlineData("LOANS", "LN_ROWKEY", "one", "91:ans historiska äventyr")]
    [InlineData("LOANS", "LN_ITEM_ROWKEY", "113a", "1")]
    [InlineData("LOANS", "LN_BRWR_ROWKEY", "", "91:ans historiska äventyr")]
    public async Task ABorrowerOrLoanWithAnUnreadableKey_IsLeftOutAndNamed(string file, string column, string text, string book)
    {
        var folder = CopyOfFixture();
        if (file == "BORROWER")
        {
            WriteFile(folder, file, new Dictionary<string, string>
            {
                ["BRWR_ROWKEY"] = text, ["BRWR_FNAME"] = "Astrid", ["BRWR_LNAME"] = "Exempel",
            });
            book = "Astrid Exempel";
        }
        else
        {
            var values = new Dictionary<string, string> { ["LN_ROWKEY"] = "1", ["LN_ITEM_ROWKEY"] = "113", ["LN_BRWR_ROWKEY"] = "2" };
            values[column] = text;
            WriteFile(folder, file, values);
        }

        var backup = await new ReaderwareBackupParser().ParseAsync(folder, TestContext.Current.CancellationToken);

        Assert.Empty(file == "BORROWER" ? backup.Borrowers : backup.Loans);
        Assert.Equal(
            new ImportMessage(ImportMessageKind.UnreadableValue, Book: book, Field: file + "." + column, Value: text),
            Assert.Single(backup.Warnings, warning => warning.Kind == ImportMessageKind.UnreadableValue));
    }

    private string CopyOfFixture()
    {
        var folder = Path.Combine(TestTemp.Root, $"rw_catalogue_{Guid.NewGuid():N}");
        Directory.CreateDirectory(folder);
        _tempDirectories.Add(folder);
        foreach (var file in Directory.GetFiles(FixtureFolder))
            File.Copy(file, Path.Combine(folder, Path.GetFileName(file)));
        return folder;
    }

    // One row with the catalogue's columns, every one not given left empty.
    private static void WriteFile(string folder, string file, IReadOnlyDictionary<string, string> values)
    {
        var columns = ReaderwareColumnCatalogue.Files[file].Select(column => column.Name).ToList();
        var writer = new StringWriter();
        using (var csv = new CsvWriter(writer, CultureInfo.InvariantCulture))
        {
            foreach (var column in columns) csv.WriteField(column);
            csv.NextRecord();
            foreach (var column in columns) csv.WriteField(values.TryGetValue(column, out var value) ? value : "");
            csv.NextRecord();
        }
        File.WriteAllBytes(Path.Combine(folder, file), Encoding.BigEndianUnicode.GetBytes(writer.ToString()));
    }

    private static void AddColumn(string folder, string file, string column)
    {
        var path = Path.Combine(folder, file);
        var lines = Encoding.BigEndianUnicode.GetString(File.ReadAllBytes(path))
            .Split('\n')
            .Select((line, index) => line.TrimEnd('\r') is { Length: > 0 } text
                ? text + (index == 0 ? "," + column : ",value") + (line.EndsWith('\r') ? "\r" : "")
                : line);
        File.WriteAllBytes(path, Encoding.BigEndianUnicode.GetBytes(string.Join('\n', lines)));
    }

    private static string[] ReadHeader(string path)
    {
        using var reader = new StreamReader(path, Encoding.BigEndianUnicode);
        using var csv = new CsvReader(reader, new CsvConfiguration(CultureInfo.InvariantCulture));
        csv.Read();
        csv.ReadHeader();
        return csv.HeaderRecord ?? [];
    }
}
