using System;
using System.Linq;
using System.Threading.Tasks;
using BookDB.Data.DbContexts;
using BookDB.Logic.Import;
using BookDB.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BookDB.TestSupport;

// A book comes across whole or not at all: what a save that fails partway leaves in the library and in the report.
public abstract partial class ReaderwareImportCases
{
    // Fails each save that adds a TEntity the test picks, as a database refusing it would, at most so many times.
    private sealed class Refuses<TEntity>(
        IDbContextFactory<BookDbContext> inner, Func<TEntity, bool>? which = null, int times = int.MaxValue,
        Func<Exception>? failure = null) : IDbContextFactory<BookDbContext> where TEntity : class
    {
        private int _left = times;

        public BookDbContext CreateDbContext()
        {
            var context = inner.CreateDbContext();
            context.SavingChanges += (_, _) =>
            {
                if (_left == 0) return;
                if (!context.ChangeTracker.Entries<TEntity>().Any(entry => entry.State == EntityState.Added && (which?.Invoke(entry.Entity) ?? true)))
                    return;
                _left--;
                throw failure?.Invoke() ?? new InvalidOperationException("The save is refused.");
            };
            return context;
        }
    }

    private static ParsedBackup LentBookWithAVolume(ParsedBook book) => new()
    {
        Books = [book],
        Volumes = [new ParsedVolume(VolumeRowKey: 1, BookRowKey: book.RowKey, VolumeNumber: 1, Title: "A volume")],
        Borrowers = [Borrower(1, "Otto")],
        Loans = [Loan(1, book.RowKey, 1)],
    };

    [Fact]
    public async Task ABookThatFailsPartway_IsLeftOutWhole_AndTheNextImportBringsItWhole()
    {
        SkipUnlessAvailable();
        var backup = LentBookWithAVolume(FillableBook(1, "Interrupted", "9780000000601"));

        var failed = await ImportAsync(new OneBackup(backup), new Refuses<BookCategory>(Factory));

        Assert.Equal(0, failed.Imported);
        Assert.Equal(
            [
                new ImportMessage(ImportMessageKind.BookFailed, Book: "Interrupted"),
                new ImportMessage(ImportMessageKind.LoanBookMissing, Book: "Interrupted", Value: "Otto Provsson"),
            ],
            failed.Messages);
        await using (var db = await Factory.CreateDbContextAsync(Token))
        {
            Assert.Equal(0, await db.Books.CountAsync(Token));
            Assert.Equal(0, await db.BookVolumes.CountAsync(Token));
            Assert.Equal(0, await db.Publishers.CountAsync(publisher => publisher.Name == "The Backup's Publisher", Token));
        }

        var completed = await ImportAsync(new OneBackup(backup));

        Assert.Equal((1, 1), (completed.Imported, completed.LoansAdded));
        Assert.Empty(completed.Messages);
        await using var check = await Factory.CreateDbContextAsync(Token);
        var book = await LibraryBookAsync(await check.Books.Select(candidate => candidate.BookId).SingleAsync(Token));
        Assert.Equal((2, 1), (book.Contributors.Count, book.Categories.Count));
        Assert.Equal(1, await check.BookVolumes.CountAsync(Token));
    }

    [Fact]
    public async Task AMatchedBookThatFailsPartway_IsLeftAsItWas_AndNothingIsReportedFilled()
    {
        SkipUnlessAvailable();
        var bookId = await AddLibraryBookAsync(new Book { Title = "Mine", Isbn = "9780000000602" });

        var result = await ImportAsync(
            new OneBackup(new ParsedBackup { Books = [FillableBook(1, "Mine", "9780000000602")] }), new Refuses<BookCategory>(Factory));

        Assert.Equal(new ImportMessage(ImportMessageKind.BookFailed, Book: "Mine"), Assert.Single(result.Messages));
        Assert.Equal(0, result.Updated);
        Assert.Empty(Listed(result.Fills));
        var book = await LibraryBookAsync(bookId);
        Assert.Equal((null, null, EnteredDay), (book.Keywords, book.PublisherId, book.Updated));
        Assert.Empty(book.Contributors);
    }

    [Fact]
    public async Task AfterABookThatFails_TheNextOneStillGetsTheNamesTheyShare()
    {
        SkipUnlessAvailable();
        var failing = FillableBook(1, "Fails", "9780000000603");
        failing.ResolvedCategoryNames = ["Backup category", "Only the first book's"];
        var refusing = new Refuses<BookCategory>(Factory, times: 1);

        var result = await ImportAsync(
            new OneBackup(new ParsedBackup { Books = [failing, FillableBook(2, "Comes across", "9780000000604")] }), refusing);

        Assert.Equal(new ImportMessage(ImportMessageKind.BookFailed, Book: "Fails"), Assert.Single(result.Messages));
        await using var db = await Factory.CreateDbContextAsync(Token);
        var book = await LibraryBookAsync(await db.Books.Select(candidate => candidate.BookId).SingleAsync(Token));
        Assert.Equal(("Comes across", "The Backup's Publisher"), (book.Title, book.Publisher?.Name));
        Assert.Equal(2, book.Contributors.Count);
        Assert.Equal(["Backup category"], book.Categories.Select(link => link.Category!.Name));
    }

    // PostgreSQL and MySQL run a book again after a timeout; SQLite reports it.
    [Fact]
    public async Task ABookTriedAgainAfterATimeout_ComesAcrossOnce()
    {
        SkipUnlessAvailable();
        var matchedId = await AddLibraryBookAsync(new Book { Title = "Mine", Isbn = "9780000000605" });
        var backup = new ParsedBackup { Books = [FillableBook(1, "Mine", "9780000000605"), FillableBook(2, "New", "9780000000606")] };

        var result = await ImportAsync(
            new OneBackup(backup), new Refuses<BookCategory>(Factory, times: 1, failure: () => new TimeoutException("Timed out.")));

        await using var db = await Factory.CreateDbContextAsync(Token);
        var retries = db.Database.CreateExecutionStrategy().RetriesOnFailure;
        Assert.Equal((1, retries ? 1 : 0), (result.Imported, result.Updated));
        Assert.Equal(retries ? 0 : 1, result.Messages.Count(message => message.Kind == ImportMessageKind.BookFailed));
        Assert.Equal(result.Updated, result.Fills!.Count(fill => fill.Field == ImportFillField.Categories));
        Assert.Equal(result.Updated, (await LibraryBookAsync(matchedId)).Categories.Count);
        Assert.Equal(2, await db.Books.CountAsync(Token));
        Assert.Equal(1, await db.Publishers.CountAsync(publisher => publisher.Name == "The Backup's Publisher", Token));
        Assert.Equal(2, await db.People.CountAsync(Token));
    }

    [Fact]
    public async Task ABookWhoseCoversFail_ComesAcrossWithEverythingElse_NewAndMatched()
    {
        SkipUnlessAvailable();
        var matchedId = await AddLibraryBookAsync(new Book { Title = "Mine", Isbn = "9780000000607" });
        var untitled = FillableBook(2, "", "9780000000608");
        var backup = new ParsedBackup
        {
            Books = [FillableBook(1, "Mine", "9780000000607"), untitled],
            FullImagesByRowKey = new() { [1] = [(0, SomeImage)], [2] = [(0, SomeImage)] },
            ThumbImagesByRowKey = new() { [1] = [(0, SomeImage)], [2] = [(0, SomeImage)] },
        };

        var result = await ImportAsync(
            new OneBackup(backup), new Refuses<BookImage>(Factory, image => image.BookImageTypeId == 0));

        Assert.Equal(
            [
                new ImportMessage(ImportMessageKind.CoverImageFailed, Book: "Mine"),
                new ImportMessage(ImportMessageKind.CoverImageFailed, Book: "2"),
            ],
            result.Messages);
        Assert.Equal((1, 1), (result.Imported, result.Updated));
        Assert.DoesNotContain(result.Fills!, fill => fill.Field == ImportFillField.CoverImages);
        Assert.Contains(result.Fills!, fill => fill.Field == ImportFillField.Thumbnails);
        await using var db = await Factory.CreateDbContextAsync(Token);
        var newId = await db.Books.Where(book => book.BookId != matchedId).Select(book => book.BookId).SingleAsync(Token);
        foreach (var bookId in new[] { matchedId, newId })
        {
            var book = await LibraryBookAsync(bookId);
            Assert.Equal((2, 1, "The Backup's Publisher"), (book.Contributors.Count, book.Categories.Count, book.Publisher?.Name));
            Assert.Equal(1, Assert.Single(book.Images).BookImageTypeId);
        }
    }

    [Fact]
    public async Task AnUntitledBookThatFails_IsNamedByItsRow()
    {
        SkipUnlessAvailable();

        var result = await ImportAsync(
            new OneBackup(new ParsedBackup { Books = [FillableBook(77, "", "9780000000609")] }), new Refuses<BookCategory>(Factory));

        Assert.Equal(new ImportMessage(ImportMessageKind.BookFailed, Book: "77"), Assert.Single(result.Messages));
    }

    [Fact]
    public async Task CategoryNamesThatAreOneToTheLibrary_GiveTheBookThatCategoryOnce_AndThePreviewListsItOnce()
    {
        SkipUnlessAvailable();
        var bookId = await AddLibraryBookAsync(new Book { Title = "Mine", Isbn = "9780000000610" });
        ParsedBook Categorised(int rowKey, string isbn) => new()
        {
            RowKey = rowKey, Title = "Categorised", Isbn = isbn,
            ResolvedCategoryNames = ["Caf\u00e9", "CAF\u00c9", "Cafe\u0301", "Other"],
        };
        var backup = new OneBackup(new ParsedBackup { Books = [Categorised(1, "9780000000610"), Categorised(2, "9780000000611")] });
        var service = new ImportService(Factory, backup, new Policy("FillMissing"),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<ImportService>.Instance);

        var preview = await service.PreviewAsync("backup", await CollectionIdAsync(), Token);
        var result = await ImportAsync(backup);

        Assert.Empty(result.Messages);
        Assert.Equal([("Categorised", ImportFillField.Categories, "Caf\u00e9; Other")], Listed(result.Fills));
        Assert.Equal(Listed(preview.Fills), Listed(result.Fills));
        await using var db = await Factory.CreateDbContextAsync(Token);
        var newId = await db.Books.Where(book => book.BookId != bookId).Select(book => book.BookId).SingleAsync(Token);
        foreach (var id in new[] { bookId, newId })
            Assert.Equal(["Caf\u00e9", "Other"], (await LibraryBookAsync(id)).Categories.Select(link => link.Category!.Name).Order(StringComparer.Ordinal));
    }
}
