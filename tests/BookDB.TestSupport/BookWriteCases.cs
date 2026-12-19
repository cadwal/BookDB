using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using BookDB.Data.DbContexts;
using BookDB.Data.Interceptors;
using BookDB.Logic.Books;
using BookDB.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BookDB.TestSupport;

/// <summary>
/// The book service's writes, which every engine's class inherits: PostgreSQL and MySQL run them under a retrying
/// execution strategy that SQLite does not have, so a write proved on SQLite alone can still fail there. Each case
/// names its rows uniquely, so the engines that share one database across tests need no fresh library.
/// </summary>
public abstract class BookWriteCases
{
    /// <summary>Why the engine cannot run here, or null when it can.</summary>
    protected virtual string? SkipReason => null;

    /// <summary>A migrated library on the engine.</summary>
    protected abstract Task<IDbContextFactory<BookDbContext>> CreateFactoryAsync(CancellationToken cancellationToken);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task<IDbContextFactory<BookDbContext>> CreateLibraryAsync()
    {
        Assert.SkipWhen(SkipReason is not null, SkipReason ?? string.Empty);
        return await CreateFactoryAsync(Token);
    }

    private static string Unique(string name) => $"{name} {Guid.NewGuid():N}";

    [Fact]
    public async Task DeletingBooks_TakesThemAndTheirLoans_AndLeavesTheRest()
    {
        var factory = await CreateLibraryAsync();
        var lent = new Book { Title = Unique("Lent") };
        var plain = new Book { Title = Unique("Plain") };
        var kept = new Book { Title = Unique("Kept") };
        var borrower = new Borrower { StatusId = 0, FirstName = Unique("Reader") };
        await using (var seed = await factory.CreateDbContextAsync(Token))
        {
            seed.Books.AddRange(lent, plain, kept);
            seed.Borrowers.Add(borrower);
            await seed.SaveChangesAsync(Token);
            foreach (var book in new[] { lent, kept })
                seed.Loans.Add(new Loan { BookId = book.BookId, BorrowerId = borrower.BorrowerId, LoanedDate = DateTime.UtcNow });
            await seed.SaveChangesAsync(Token);
        }

        await new BookService(factory).DeleteBooksAsync([lent.BookId, plain.BookId], Token);

        await using var db = await factory.CreateDbContextAsync(Token);
        int[] seeded = [lent.BookId, plain.BookId, kept.BookId];
        Assert.Equal([kept.BookId], await db.Books.Where(b => seeded.Contains(b.BookId)).Select(b => b.BookId).ToListAsync(Token));
        Assert.Equal([kept.BookId], await db.Loans.Where(l => l.BorrowerId == borrower.BorrowerId).Select(l => l.BookId).ToListAsync(Token));
    }

    [Theory]
    [InlineData("@A", "@A")]
    [InlineData("@A", "@a")]
    [InlineData("AB", "ab")]
    public async Task ASecondBookByAPerson_IsCreditedToThatPerson(string firstPrefix, string secondPrefix)
    {
        var factory = await CreateLibraryAsync();
        var service = new BookService(factory);
        var name = Unique("sa Larsson");
        // A capital outside ASCII, which SQLite's lower() leaves as it is.
        var first = await service.AddBookWithContributorsAsync(
            new Book { Title = Unique("First") }, [firstPrefix.Replace('@', '\u00C5') + name], Token);
        var second = await service.AddBookWithContributorsAsync(
            new Book { Title = Unique("Second") }, [secondPrefix.Replace('@', '\u00C5') + name], Token);

        Assert.Equal(await CreditedPersonIdAsync(factory, first.BookId), await CreditedPersonIdAsync(factory, second.BookId));
    }

    private static async Task<int> CreditedPersonIdAsync(IDbContextFactory<BookDbContext> factory, int bookId)
    {
        await using var db = await factory.CreateDbContextAsync(Token);
        return await db.BookContributors.Where(credit => credit.BookId == bookId).Select(credit => credit.PersonId).SingleAsync(Token);
    }

    [Fact]
    public async Task AContributorSaveThatFails_LeavesTheBooksPeopleAsTheyWere()
    {
        var factory = await CreateLibraryAsync();
        var service = new BookService(factory);
        var book = await service.AddBookWithContributorsAsync(new Book { Title = Unique("Credited") }, [Unique("Kept")], Token);
        var before = await CreditedAsync(factory, book.BookId);
        var newcomer = Unique("Newcomer");

        // The second role does not exist, so the save fails after the first person was added.
        await Assert.ThrowsAnyAsync<Exception>(() => service.UpdateBookContributorsAsync(
            book.BookId, [new ContributorEntry(newcomer, 1), new ContributorEntry(Unique("Nobody"), 1_000_000)], Token));

        Assert.Single(before);
        Assert.Equal(before, await CreditedAsync(factory, book.BookId));
        await using var db = await factory.CreateDbContextAsync(Token);
        Assert.False(await db.People.AnyAsync(person => person.DisplayName == newcomer, Token));
    }

    /// <summary>A save writes every column of its copy, so one from a copy read before another save would write that
    /// save's changes back. A copy read since is saved: the stored time it is checked against reads back exactly.</summary>
    [Fact]
    public async Task ASaveFromACopyReadBeforeAnotherSave_IsRefused_AndWritesNothing()
    {
        var factory = await CreateLibraryAsync();
        var service = new BookService(factory);
        var title = Unique("Edited twice");
        var added = await service.AddBookAsync(new Book { Title = title }, Token);
        var first = (await service.GetBookByIdAsync(added.BookId, Token))!.CopyOfColumns();
        var second = (await service.GetBookByIdAsync(added.BookId, Token))!.CopyOfColumns();

        first.Subtitle = "First";
        await service.UpdateBookAsync(first, Token);
        second.Comments = "Second";
        var refused = await Assert.ThrowsAsync<BookChangedElsewhereException>(() => service.UpdateBookAsync(second, Token));

        Assert.Equal(added.BookId, refused.BookId);
        var stored = (await service.GetBookByIdAsync(added.BookId, Token))!;
        Assert.Equal("First", stored.Subtitle);
        Assert.Null(stored.Comments);

        var third = stored.CopyOfColumns();
        third.Comments = "Third";
        await service.UpdateBookAsync(third, Token);
        var again = (await service.GetBookByIdAsync(added.BookId, Token))!;
        Assert.Equal(("First", "Third"), (again.Subtitle, again.Comments));
    }

    /// <summary>The book an add returns carries the time it was stored with, to the precision the engine keeps, so it saves
    /// without being read first.</summary>
    [Fact]
    public async Task ABookSavedAsItWasAdded_IsSaved()
    {
        var factory = await CreateLibraryAsync();
        var service = new BookService(factory);
        var added = await service.AddBookAsync(new Book { Title = Unique("Saved as added") }, Token);

        added.Subtitle = "Saved";
        await service.UpdateBookAsync(added, Token);

        Assert.Equal("Saved", (await service.GetBookByIdAsync(added.BookId, Token))!.Subtitle);
    }

    [Fact]
    public async Task ASaveOfABookDeletedSinceItWasRead_IsRefused()
    {
        var factory = await CreateLibraryAsync();
        var service = new BookService(factory);
        var added = await service.AddBookAsync(new Book { Title = Unique("Deleted") }, Token);
        var copy = (await service.GetBookByIdAsync(added.BookId, Token))!.CopyOfColumns();
        await service.DeleteBooksAsync([added.BookId], Token);

        copy.Subtitle = "Edited";
        await Assert.ThrowsAsync<BookChangedElsewhereException>(() => service.UpdateBookAsync(copy, Token));
    }

    /// <summary>The check and the write hold the book between them: a save that starts while another transaction holds
    /// it waits, and is then checked against what that transaction wrote.</summary>
    [Fact]
    public async Task ASaveWhileAnotherTransactionHoldsTheBook_WaitsForIt_AndIsThenRefused()
    {
        var factory = await CreateLibraryAsync();
        var service = new BookService(factory);
        var added = await service.AddBookAsync(new Book { Title = Unique("Held") }, Token);
        var copy = (await service.GetBookByIdAsync(added.BookId, Token))!.CopyOfColumns();
        copy.Subtitle = "Waited";

        await using var holder = await factory.CreateDbContextAsync(Token);
        await holder.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            await using var transaction = await holder.Database.BeginTransactionAsync(Token);
            await holder.Books.Where(book => book.BookId == added.BookId).Select(book => book.Updated).ForUpdate().FirstAsync(Token);

            // On its own thread: SQLite's provider waits for a lock synchronously, under its asynchronous calls.
            var save = Task.Run(() => service.UpdateBookAsync(copy, Token), Token);
            Assert.NotSame(save, await Task.WhenAny(save, Task.Delay(TimeSpan.FromMilliseconds(500), Token)));

            await holder.Books.Where(book => book.BookId == added.BookId).ExecuteUpdateAsync(set => set
                .SetProperty(book => book.Subtitle, "Held")
                .SetProperty(book => book.Updated, added.Updated.AddSeconds(1)), Token);
            await transaction.CommitAsync(Token);
            await Assert.ThrowsAsync<BookChangedElsewhereException>(() => save);
        });

        Assert.Equal("Held", (await service.GetBookByIdAsync(added.BookId, Token))!.Subtitle);
    }

    [Fact]
    public async Task AmountsAndWeight_KeepEveryDecimal_AndGainNone()
    {
        var factory = await CreateLibraryAsync();
        var service = new BookService(factory);
        decimal[] given = [12.555m, 1234567890.75m, 0.0001m, 1.23456m, 40m, 1.005m, -2.125m, 100.5m];
        var added = await service.AddBookAsync(new Book
        {
            Title = Unique("Measured"),
            PurchasePrice = given[0],
            ListPrice = given[1],
            SalePrice = given[2],
            Weight = given[3],
            ItemValue = given[4],
            AmazonNewValue = given[5],
            AmazonUsedValue = given[6],
            AmazonCollectibleValue = given[7],
        }, Token);

        var book = (await service.GetBookByIdAsync(added.BookId, Token))!;

        decimal?[] stored =
        [
            book.PurchasePrice, book.ListPrice, book.SalePrice, book.Weight, book.ItemValue,
            book.AmazonNewValue, book.AmazonUsedValue, book.AmazonCollectibleValue,
        ];
        Assert.Equal(given.Select(amount => (decimal?)amount), stored);
        // An edit box shows the zeros a fixed scale adds. SQLite gives a whole amount one decimal.
        Assert.All(given.Zip(stored), pair => Assert.InRange(pair.Second!.Value.Scale, 0, Math.Max(pair.First.Scale, (byte)1)));
    }

    [Fact]
    public async Task ADuplicate_HasTheOriginalsVolumesChaptersAndTheirPeople_ButNoChapterRead()
    {
        var factory = await CreateLibraryAsync();
        var service = new BookService(factory);
        var original = await service.AddBookWithContributorsAsync(new Book { Title = Unique("Anthology") }, [Unique("Editor")], Token);
        var personId = await CreditedPersonIdAsync(factory, original.BookId);
        await using (var seed = await factory.CreateDbContextAsync(Token))
        {
            var rating = new Rating { Name = Unique("Rated"), NumericValue = 4 };
            var story = new BookChapter
            {
                ChapterNumber = 1, Title = "Story", Rating = rating, Favorite = true, ReadCount = 3,
                Comments = "Read aloud.", MediaLink = "https://example.org/story",
                Contributors = { new BookChapterContributor { PersonId = personId, ContributorRoleId = 1 } },
            };
            seed.BookVolumes.AddRange(
                new BookVolume { BookId = original.BookId, VolumeNumber = 1, Title = "One", Chapters = { story, new BookChapter { ChapterNumber = 2, Title = "Coda" } } },
                new BookVolume { BookId = original.BookId, VolumeNumber = 2, Title = "Two" });
            await seed.SaveChangesAsync(Token);
        }

        var duplicate = await service.DuplicateBookAsync(original.BookId, ct: Token);

        var before = await service.GetBookContentsAsync(original.BookId, Token);
        var after = await service.GetBookContentsAsync(duplicate.BookId, Token);
        Assert.Equal(2, before.Count);
        Assert.Equal(Describe(before, readCount: _ => 0), Describe(after, readCount: chapter => chapter.ReadCount));
        Assert.Equal(3, before[0].Chapters.First().ReadCount);
        Assert.Empty(before.Select(volume => volume.BookVolumeId).Intersect(after.Select(volume => volume.BookVolumeId)));
    }

    private static string UniqueIsbn() => "978" + Random.Shared.NextInt64(1_000_000_000, 10_000_000_000);

    [Fact]
    public async Task AnIsbnAnotherBookHas_IsNamedAsTheReason_AndTheBookIsUnchanged()
    {
        var factory = await CreateLibraryAsync();
        var service = new BookService(factory);
        var isbn = UniqueIsbn();
        await service.AddBookAsync(new Book { Title = Unique("First"), Isbn = isbn }, Token);
        var second = await service.AddBookAsync(new Book { Title = Unique("Second") }, Token);
        var edited = (await service.GetBookByIdAsync(second.BookId, Token))!.CopyOfColumns();
        edited.Isbn = isbn;

        var refused = await Assert.ThrowsAsync<DuplicateIsbnException>(() => service.UpdateBookAsync(edited, Token));

        Assert.Equal(isbn, refused.Isbn);
        Assert.Null((await service.GetBookByIdAsync(second.BookId, Token))!.Isbn);
    }

    [Fact]
    public async Task SavingACopyOfABooksColumns_LeavesItsPeopleAndWhatItRefersTo()
    {
        var factory = await CreateLibraryAsync();
        var service = new BookService(factory);
        var publisher = new Publisher { Name = Unique("House") };
        await using (var seed = await factory.CreateDbContextAsync(Token))
        {
            seed.Publishers.Add(publisher);
            await seed.SaveChangesAsync(Token);
        }
        var added = await service.AddBookWithContributorsAsync(
            new Book { Title = Unique("Book"), PublisherId = publisher.PublisherId }, [Unique("Author")], Token);
        var original = (await service.GetBookByIdAsync(added.BookId, Token))!;

        var copy = original.CopyOfColumns();
        Assert.All(
            typeof(Book).GetProperties().Where(property => property.PropertyType.Namespace == typeof(Book).Namespace),
            property => Assert.Null(property.GetValue(copy)));
        copy.Subtitle = "Edited";
        await service.UpdateBookAsync(copy, Token);

        Assert.Null(original.Subtitle);
        Assert.Equal(publisher.Name, original.Publisher?.Name);
        var stored = (await service.GetBookByIdAsync(added.BookId, Token))!;
        Assert.Equal("Edited", stored.Subtitle);
        Assert.Equal(publisher.PublisherId, stored.PublisherId);
        Assert.Single(stored.Contributors);
    }

    private static string[] Describe(IReadOnlyList<BookVolume> volumes, Func<BookChapter, int> readCount) =>
    [
        .. volumes.SelectMany(volume => volume.Chapters
            .Select(chapter => string.Join('|', volume.VolumeNumber, chapter.ChapterNumber, chapter.Title, chapter.RatingId, chapter.Favorite,
                readCount(chapter), chapter.Comments, chapter.MediaLink,
                string.Join(',', chapter.Contributors.Select(credit => $"{credit.PersonId}/{credit.ContributorRoleId}"))))
            .Prepend($"{volume.VolumeNumber}|{volume.Title}")),
    ];

    private static async Task<int[]> CreditedAsync(IDbContextFactory<BookDbContext> factory, int bookId)
    {
        await using var db = await factory.CreateDbContextAsync(Token);
        return await db.BookContributors.Where(credit => credit.BookId == bookId).Select(credit => credit.PersonId).ToArrayAsync(Token);
    }
}
