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

public sealed class ReaderwareVolumeParserTests : IDisposable
{
    private static readonly string FixtureFolder = Path.Combine(AppContext.BaseDirectory, "TestData", "ReaderwareLoans");

    private readonly List<string> _tempDirectories = [];

    public void Dispose()
    {
        foreach (var directory in _tempDirectories.Where(Directory.Exists))
            Directory.Delete(directory, recursive: true);
    }

    [Fact]
    public async Task TheFixturesVolumes_AreReadWithTheirTitles()
    {
        var backup = await new ReaderwareBackupParser().ParseAsync(FixtureFolder, TestContext.Current.CancellationToken);

        Assert.Equal(
            [(247, 109, 1, (string?)null), (256, 113, 1, null), (271, 118, 1, "111"), (901, 900, 1, "Modelled volume")],
            backup.Volumes.Select(volume => (volume.VolumeRowKey, volume.BookRowKey, volume.VolumeNumber, volume.Title)));
    }

    [Fact]
    public async Task TheFixturesChapters_AreReadWithEverythingReaderwareKept()
    {
        var backup = await new ReaderwareBackupParser().ParseAsync(FixtureFolder, TestContext.Current.CancellationToken);

        var first = backup.Chapters.Single(chapter => chapter.ChapterRowKey == 811);
        Assert.Equal(("1", "1", true, 1), (first.Title, first.RatingName, first.Favorite, first.ReadCount));
        Assert.Equal([new ParsedChapterPerson("Author", "Fredrik Påhittad")], first.People);
        Assert.Equal("2", backup.Chapters.Single(chapter => chapter.ChapterRowKey == 813).RatingName);

        var modelled = backup.Chapters.Single(chapter => chapter.ChapterRowKey == 902);
        Assert.Equal(
            [
                new ParsedChapterPerson("Author", "Maja Modellerad"), new ParsedChapterPerson("Illustrator", "Nils Tecknad"),
                new ParsedChapterPerson("Translator", "Olga Översatt"), new ParsedChapterPerson("Editor", "Per Redigerad"),
            ],
            modelled.People);
        Assert.Equal("Modelled chapter comment", modelled.Comments);
        Assert.Equal("https://example.com/modelled-chapter", modelled.MediaLink);
    }

    [Fact]
    public async Task OnlyTheFixturesTwoBooksWithContentHaveRealChapters()
    {
        var backup = await new ReaderwareBackupParser().ParseAsync(FixtureFolder, TestContext.Current.CancellationToken);

        Assert.Equal([811, 812, 813, 902], backup.Chapters.Where(chapter => chapter.IsReal).Select(chapter => chapter.ChapterRowKey));
        Assert.Equal(6, backup.Chapters.Count(chapter => !chapter.IsReal));
    }

    [Fact]
    public async Task TheFixturesVolumesAndChapters_RaiseNoWarningOfTheirOwn()
    {
        var backup = await new ReaderwareBackupParser().ParseAsync(FixtureFolder, TestContext.Current.CancellationToken);

        Assert.DoesNotContain(backup.Warnings, warning => warning.Kind == ImportMessageKind.UnreadableValue);
    }

    public static TheoryData<string, string> EachColumnThatMakesAChapterReal() => new()
    {
        { "CHP_TITLE", "Title" },
        { "CHP_AUTHOR", "15" },
        { "CHP_ILLUSTRATOR", "15" },
        { "CHP_TRANSLATOR", "15" },
        { "CHP_EDITOR", "15" },
        { "CHP_MY_RATING", "1" },
        { "CHP_FAVORITE", "true" },
        { "CHP_READ_COUNT", "1" },
        { "CHP_COMMENTS", "A comment" },
        { "CHP_MEDIA_URL", "https://example.com" },
    };

    [Theory]
    [MemberData(nameof(EachColumnThatMakesAChapterReal))]
    public async Task AChapterWithOnlyThisColumnSet_IsReal(string column, string value)
    {
        var folder = CopyOfFixture();
        WriteChapters(folder, new Dictionary<string, string> { ["ROWKEY"] = "50", ["VOL_ID"] = "247", ["CHP_NUMBER"] = "9", [column] = value });

        var backup = await new ReaderwareBackupParser().ParseAsync(folder, TestContext.Current.CancellationToken);

        Assert.True(Assert.Single(backup.Chapters).IsReal);
    }

    [Fact]
    public async Task AChapterWithNothingSet_IsNotReal_AndAZeroReadCountAndFalseFavoriteDoNotMakeItOne()
    {
        var folder = CopyOfFixture();
        WriteChapters(folder, new Dictionary<string, string>
        {
            ["ROWKEY"] = "50", ["VOL_ID"] = "247", ["CHP_NUMBER"] = "9",
            ["CHP_AUTHOR"] = "-1", ["CHP_MY_RATING"] = "-1", ["CHP_FAVORITE"] = "false", ["CHP_READ_COUNT"] = "0",
        });

        var backup = await new ReaderwareBackupParser().ParseAsync(folder, TestContext.Current.CancellationToken);

        Assert.False(Assert.Single(backup.Chapters).IsReal);
    }

    [Fact]
    public async Task TextOfSpaces_IsKeptAsWritten()
    {
        var folder = CopyOfFixture();
        WriteChapters(folder, new Dictionary<string, string> { ["ROWKEY"] = "50", ["VOL_ID"] = "247", ["CHP_NUMBER"] = "9", ["CHP_TITLE"] = "   " });

        var backup = await new ReaderwareBackupParser().ParseAsync(folder, TestContext.Current.CancellationToken);

        var chapter = Assert.Single(backup.Chapters);
        Assert.Equal("   ", chapter.Title);
        Assert.True(chapter.IsReal);
    }

    [Fact]
    public async Task AReadCountThatDoesNotRead_IsNamedWithItsBook_AndTheChapterStillComesAcross()
    {
        var folder = CopyOfFixture();
        WriteChapters(folder, new Dictionary<string, string>
        {
            ["ROWKEY"] = "50", ["VOL_ID"] = "271", ["CHP_NUMBER"] = "9", ["CHP_READ_COUNT"] = "many",
        });

        var backup = await new ReaderwareBackupParser().ParseAsync(folder, TestContext.Current.CancellationToken);

        Assert.Equal(0, Assert.Single(backup.Chapters).ReadCount);
        Assert.Equal(
            new ImportMessage(ImportMessageKind.UnreadableValue, Book: "1", Field: "READERWARE_CHAPTERS.CHP_READ_COUNT", Value: "many"),
            Assert.Single(backup.Warnings, warning => warning.Kind == ImportMessageKind.UnreadableValue));
    }

    [Fact]
    public void AVolumeIsReal_WhenItHasATitleOrARealChapter()
    {
        Assert.False(new ParsedVolume(1, 1, 1).IsReal(hasRealChapter: false));
        Assert.True(new ParsedVolume(1, 1, 1, "A title").IsReal(hasRealChapter: false));
        Assert.True(new ParsedVolume(1, 1, 1).IsReal(hasRealChapter: true));
        Assert.True(new ParsedVolume(1, 1, 1, "   ").IsReal(hasRealChapter: false));
    }
    private string CopyOfFixture()
    {
        var folder = Path.Combine(TestTemp.Root, $"rw_volumes_{Guid.NewGuid():N}");
        Directory.CreateDirectory(folder);
        _tempDirectories.Add(folder);
        foreach (var file in Directory.GetFiles(FixtureFolder))
            File.Copy(file, Path.Combine(folder, Path.GetFileName(file)));
        return folder;
    }

    // The fixture's chapter file replaced by one row of the catalogue's columns, every one not given left empty.
    private static void WriteChapters(string folder, IReadOnlyDictionary<string, string> values)
    {
        var columns = ReaderwareColumnCatalogue.Files[ReaderwareColumnCatalogue.ChapterFile].Select(column => column.Name).ToList();
        var writer = new StringWriter();
        using (var csv = new CsvWriter(writer, CultureInfo.InvariantCulture))
        {
            foreach (var column in columns) csv.WriteField(column);
            csv.NextRecord();
            foreach (var column in columns) csv.WriteField(values.TryGetValue(column, out var value) ? value : "");
            csv.NextRecord();
        }
        File.WriteAllBytes(Path.Combine(folder, ReaderwareColumnCatalogue.ChapterFile), Encoding.BigEndianUnicode.GetBytes(writer.ToString()));
    }
}
