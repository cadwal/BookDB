using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using BookDB.Data.DbContexts;
using BookDB.Logic.Import;
using BookDB.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BookDB.TestSupport;

// The volumes and chapters half of the Readerware import's cases.
public abstract partial class ReaderwareImportCases
{
    private const string BookWithRealVolumeIsbn = "1";
    private const string ModelledBookTitle = "Modelled book with every field";

    // Fails the save that adds volumes, as a database refusing them would.
    private sealed class RefusesVolumes(IDbContextFactory<BookDbContext> inner) : IDbContextFactory<BookDbContext>
    {
        public BookDbContext CreateDbContext()
        {
            var context = inner.CreateDbContext();
            context.SavingChanges += (_, _) =>
            {
                if (context.ChangeTracker.Entries<BookVolume>().Any(entry => entry.State == EntityState.Added))
                    throw new InvalidOperationException("The volumes are refused.");
            };
            return context;
        }
    }

    private async Task<List<BookVolume>> VolumesAsync()
    {
        await using var db = await Factory.CreateDbContextAsync(Token);
        return await db.BookVolumes
            .Include(volume => volume.Book)
            .Include(volume => volume.Chapters).ThenInclude(chapter => chapter.Rating)
            .Include(volume => volume.Chapters).ThenInclude(chapter => chapter.Contributors).ThenInclude(link => link.Person)
            .Include(volume => volume.Chapters).ThenInclude(chapter => chapter.Contributors).ThenInclude(link => link.ContributorRole)
            .OrderBy(volume => volume.Book!.Title).ThenBy(volume => volume.VolumeNumber)
            .ToListAsync(Token);
    }

    private static (string Role, string Person)[] PeopleOf(BookChapter chapter) =>
        chapter.Contributors
            .Select(link => (link.ContributorRole!.Code, link.Person!.DisplayName))
            .OrderBy(pair => pair.Code, StringComparer.Ordinal)
            .ToArray();

    private static ParsedChapter Chapter(int rowKey, int volumeRowKey, int number, string? title = null, bool favorite = false) =>
        new(rowKey, volumeRowKey, number, Title: title, Favorite: favorite);

    [Fact]
    public async Task TheFixturesRealVolumesAndChapters_ComeAcrossWithTheirContent()
    {
        SkipUnlessAvailable();

        var result = await ImportFixtureAsync();

        Assert.Empty(result.Messages);
        var volumes = await VolumesAsync();
        Assert.Equal(["1", ModelledBookTitle], volumes.Select(volume => volume.Book!.Title));
        Assert.Equal(4, volumes.Sum(volume => volume.Chapters.Count));

        var titled = volumes[0];
        Assert.Equal((1, "111"), (titled.VolumeNumber, titled.Title));
        var chapters = titled.Chapters.OrderBy(chapter => chapter.ChapterNumber).ToList();
        Assert.Equal([1, 2, 3], chapters.Select(chapter => chapter.ChapterNumber));
        Assert.All(chapters, chapter => Assert.Equal("1", chapter.Title));
        Assert.Equal(["1", "1", "2"], chapters.Select(chapter => chapter.Rating!.Name));
        Assert.Equal([true, false, false], chapters.Select(chapter => chapter.Favorite));
        Assert.Equal([1, 2, 3], chapters.Select(chapter => chapter.ReadCount));
        Assert.Equal(
            [("Author", "Fredrik Påhittad"), ("Author", "Bertil Prov"), ("Author", "Astrid Exempel")],
            chapters.Select(chapter => Assert.Single(PeopleOf(chapter))));

        var modelled = volumes[1];
        Assert.Equal("Modelled volume", modelled.Title);
        var chapter0 = Assert.Single(modelled.Chapters);
        Assert.Equal("Modelled chapter", chapter0.Title);
        Assert.Equal("1", chapter0.Rating!.Name);
        Assert.True(chapter0.Favorite);
        Assert.Equal(2, chapter0.ReadCount);
        Assert.Equal("Modelled chapter comment", chapter0.Comments);
        Assert.Equal("https://example.com/modelled-chapter", chapter0.MediaLink);
        Assert.Equal(
            [("Author", "Maja Modellerad"), ("Editor", "Per Redigerad"), ("Illustrator", "Nils Tecknad"), ("Translator", "Olga Översatt")],
            PeopleOf(chapter0));
    }

    [Fact]
    public async Task AReaderwareDefaultVolume_WithOnlyEmptyChapters_IsNotImported()
    {
        SkipUnlessAvailable();

        await ImportFixtureAsync();

        await using var db = await Factory.CreateDbContextAsync(Token);
        foreach (var isbn in new[] { "9789176215197", "9789176217092" })
        {
            var bookId = await db.Books.Where(book => book.Isbn == isbn).Select(book => book.BookId).SingleAsync(Token);
            Assert.False(await db.BookVolumes.AnyAsync(volume => volume.BookId == bookId, Token));
        }
        Assert.Equal(2, await db.BookVolumes.CountAsync(Token));
    }

    [Fact]
    public async Task AChapterPersonWhoIsAlsoTheBooksPerson_IsOnePersonInTheLibrary()
    {
        SkipUnlessAvailable();
        int existingId;
        await using (var db = await Factory.CreateDbContextAsync(Token))
        {
            var person = new Person { DisplayName = "Bertil Prov", SortName = "Prov, Bertil" };
            db.People.Add(person);
            await db.SaveChangesAsync(Token);
            existingId = person.PersonId;
        }

        await ImportFixtureAsync();

        await using var check = await Factory.CreateDbContextAsync(Token);
        Assert.Equal(1, await check.People.CountAsync(person => person.DisplayName == "Bertil Prov", Token));
        var link = await check.BookChapterContributors.SingleAsync(link => link.PersonId == existingId, Token);
        Assert.Equal(2, (await check.BookChapters.SingleAsync(chapter => chapter.BookChapterId == link.BookChapterId, Token)).ChapterNumber);
        // The book 118's author is also its first chapter's: one row in Person serves both.
        var fredrik = await check.People.SingleAsync(person => person.DisplayName == "Fredrik Påhittad", Token);
        Assert.True(await check.BookContributors.AnyAsync(contributor => contributor.PersonId == fredrik.PersonId, Token));
        Assert.True(await check.BookChapterContributors.AnyAsync(contributor => contributor.PersonId == fredrik.PersonId, Token));
    }

    [Fact]
    public async Task ARealVolume_KeepsItsEmptyChapters_AndAnUntitledOneWithARealChapterComesAcross()
    {
        SkipUnlessAvailable();
        var backup = new ParsedBackup
        {
            Books = [Book(1, "Titled"), Book(2, "Untitled"), Book(3, "Spaces")],
            Volumes =
            [
                new ParsedVolume(10, 1, 1, "Named"),
                new ParsedVolume(20, 2, 1),
                new ParsedVolume(30, 3, 1, "   "),
            ],
            Chapters =
            [
                Chapter(100, 10, 1), Chapter(101, 10, 2), Chapter(102, 10, 3),
                Chapter(200, 20, 1), Chapter(201, 20, 2, favorite: true), Chapter(202, 20, 3),
                Chapter(300, 30, 1),
            ],
        };

        var result = await ImportAsync(new OneBackup(backup));

        Assert.Empty(result.Messages);
        var volumes = await VolumesAsync();
        Assert.Equal(["Spaces", "Titled", "Untitled"], volumes.Select(volume => volume.Book!.Title).Order(StringComparer.Ordinal));
        Assert.Equal(3, volumes.Single(volume => volume.Book!.Title == "Titled").Chapters.Count);
        var untitled = volumes.Single(volume => volume.Book!.Title == "Untitled");
        Assert.Null(untitled.Title);
        Assert.Equal([1, 2, 3], untitled.Chapters.Select(chapter => chapter.ChapterNumber).Order());
        Assert.Equal("   ", volumes.Single(volume => volume.Book!.Title == "Spaces").Title);
    }

    [Fact]
    public async Task AVolumeWithNoTitleAndNoRealChapter_IsNotImported_WhateverItHoldsThatIsEmpty()
    {
        SkipUnlessAvailable();
        var backup = new ParsedBackup
        {
            Books = [Book(1, "Plain")],
            Volumes = [new ParsedVolume(10, 1, 1)],
            Chapters = [Chapter(100, 10, 1), Chapter(101, 10, 2), new ParsedChapter(102, 10, 3, ReadCount: 0, People: [])],
        };

        await ImportAsync(new OneBackup(backup));

        Assert.Empty(await VolumesAsync());
        await using var db = await Factory.CreateDbContextAsync(Token);
        Assert.Equal(0, await db.BookChapters.CountAsync(Token));
    }

    [Fact]
    public async Task AMatchedBookWithNoVolumes_GetsTheImportsRealOnes()
    {
        SkipUnlessAvailable();
        int bookId;
        await using (var db = await Factory.CreateDbContextAsync(Token))
        {
            var book = new Book { Title = "Already here", Isbn = BookWithRealVolumeIsbn };
            db.Books.Add(book);
            await db.SaveChangesAsync(Token);
            bookId = book.BookId;
        }

        var result = await ImportFixtureAsync();

        Assert.Empty(result.Messages);
        var volume = (await VolumesAsync()).Single(volume => volume.BookId == bookId);
        Assert.Equal("111", volume.Title);
        Assert.Equal(3, volume.Chapters.Count);
    }

    [Fact]
    public async Task AMatchedBookWithVolumes_KeepsItsOwn_AndTheImportSaysSo()
    {
        SkipUnlessAvailable();
        int bookId;
        await using (var db = await Factory.CreateDbContextAsync(Token))
        {
            var book = new Book { Title = "Already here", Isbn = BookWithRealVolumeIsbn };
            db.Books.Add(book);
            await db.SaveChangesAsync(Token);
            bookId = book.BookId;
            db.BookVolumes.Add(new BookVolume { BookId = bookId, VolumeNumber = 5, Title = "Mine", Chapters = [new BookChapter { ChapterNumber = 1 }] });
            await db.SaveChangesAsync(Token);
        }

        var result = await ImportFixtureAsync();

        var kept = Assert.Single(result.Messages);
        Assert.Equal(new ImportMessage(ImportMessageKind.VolumesKept, Book: "1"), kept);
        var volumes = await VolumesAsync();
        var own = Assert.Single(volumes, volume => volume.BookId == bookId);
        Assert.Equal((5, "Mine", 1), (own.VolumeNumber, own.Title, own.Chapters.Count));
        Assert.Equal(2, volumes.Count);
    }

    [Fact]
    public async Task ASecondImport_AddsNoVolumes_AndNamesTheBooksThatKeepTheirs()
    {
        SkipUnlessAvailable();
        await ImportFixtureAsync();

        var second = await ImportFixtureAsync();

        Assert.Equal(
            [new ImportMessage(ImportMessageKind.VolumesKept, Book: "1"), new ImportMessage(ImportMessageKind.VolumesKept, Book: ModelledBookTitle)],
            second.Messages.OrderBy(message => message.Book, StringComparer.Ordinal));
        var volumes = await VolumesAsync();
        Assert.Equal(2, volumes.Count);
        Assert.Equal(4, volumes.Sum(volume => volume.Chapters.Count));
    }

    [Fact]
    public async Task AVolumeWriteThatFails_IsReported_WritesNoVolume_AndKeepsTheBooks()
    {
        SkipUnlessAvailable();

        var result = await ImportFixtureAsync(new RefusesVolumes(Factory));

        Assert.Equal(new ImportMessage(ImportMessageKind.VolumesAndChaptersFailed), Assert.Single(result.Messages));
        Assert.Empty(await VolumesAsync());
        await using var db = await Factory.CreateDbContextAsync(Token);
        Assert.Equal(4, await db.Books.CountAsync(Token));
    }
}
