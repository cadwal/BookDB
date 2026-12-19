using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using BookDB.Data.DbContexts;
using BookDB.Data.Interfaces;
using BookDB.Logic.Library;
using BookDB.Logic.Lookups;
using BookDB.Models.Configuration;
using BookDB.Models.Entities;
using BookDB.Models.Interfaces;
using BookDB.Models.Results;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BookDB.TestSupport;

/// <summary>
/// The text normalization pass's cases, which every engine's class inherits: decomposed text in any table comes back
/// composed and counted per column, a lookup name that composing makes equal to another is merged into it, one in a
/// table with no merge is left and named, and a failure leaves the library as it was. A restore is no such pass: it
/// keeps the archive's text as it is. A decomposed value is written
/// with <c>ExecuteUpdate</c>, which the context's own composing never sees, as a library from before it was.
/// </summary>
public abstract class TextNormalizationCases : IAsyncLifetime
{
    // An a with a ring above as one code point, and as "a" followed by a combining ring above.
    protected const string ComposedA = "\u00E5";
    protected const string DecomposedA = "a\u030A";

    private ServiceProvider? _services;

    /// <summary>Why the engine cannot run here, or null when it can.</summary>
    protected virtual string? SkipReason => null;

    /// <summary>
    /// Whether the engine's unique indexes tell a decomposed name from its composed form. MySQL's and MariaDB's
    /// <c>utf8mb4_unicode_ci</c> already holds them equal, so two such rows cannot exist there to collide.
    /// </summary>
    protected virtual bool UniqueIndexesTellCompositionApart => true;

    /// <summary>A new, migrated, empty library on the engine.</summary>
    protected abstract Task<ServiceProvider> CreateLibraryAsync(CancellationToken cancellationToken);

    protected static CancellationToken Token => TestContext.Current.CancellationToken;

    protected IDbContextFactory<BookDbContext> Factory => _services!.GetRequiredService<IDbContextFactory<BookDbContext>>();

    private TextNormalizationPass Pass => new(Factory);

    public async ValueTask InitializeAsync()
    {
        if (SkipReason is null)
            _services = await CreateLibraryAsync(Token);
    }

    public virtual async ValueTask DisposeAsync()
    {
        if (_services is not null)
            await _services.DisposeAsync();
    }

    private void SkipUnlessAvailable() => Assert.SkipWhen(SkipReason is not null, SkipReason ?? string.Empty);

    private void SkipUnlessCollisionsCanExist()
    {
        SkipUnlessAvailable();
        Assert.SkipUnless(UniqueIndexesTellCompositionApart,
            "The engine's collation holds a decomposed name equal to its composed form, so they cannot collide.");
    }

    [Fact]
    public async Task DecomposedTextInEveryKindOfTable_IsComposed_AndCountedPerColumn()
    {
        SkipUnlessAvailable();
        int bookId, untouchedBookId, personId, publisherId, borrowerId;
        await using (var db = await Factory.CreateDbContextAsync(Token))
        {
            var book = new Book { Title = "placeholder", Comments = "placeholder" };
            var untouched = new Book { Title = "Fr" + ComposedA + "n" };
            var person = new Person { DisplayName = "placeholder", SortName = "placeholder" };
            var publisher = new Publisher { Name = "placeholder" };
            var borrower = new Borrower { FirstName = "placeholder" };
            db.AddRange(book, untouched, person, publisher, borrower);
            await db.SaveChangesAsync(Token);
            (bookId, untouchedBookId, personId, publisherId, borrowerId) =
                (book.BookId, untouched.BookId, person.PersonId, publisher.PublisherId, borrower.BorrowerId);

            await db.Books.Where(b => b.BookId == bookId).ExecuteUpdateAsync(s => s
                .SetProperty(b => b.Title, "Fr" + DecomposedA + "n")
                .SetProperty(b => b.Comments, "Sk" + DecomposedA + "p"), Token);
            await db.People.Where(p => p.PersonId == personId).ExecuteUpdateAsync(s => s
                .SetProperty(p => p.DisplayName, DecomposedA + "sa Larsson"), Token);
            await db.Publishers.Where(p => p.PublisherId == publisherId).ExecuteUpdateAsync(s => s
                .SetProperty(p => p.Name, "Fr" + DecomposedA + "n Bok"), Token);
            await db.Borrowers.Where(b => b.BorrowerId == borrowerId).ExecuteUpdateAsync(s => s
                .SetProperty(b => b.FirstName, "M" + DecomposedA + "ns"), Token);
        }

        var result = await Pass.RunAsync(Token);

        await using (var db = await Factory.CreateDbContextAsync(Token))
        {
            var book = await db.Books.SingleAsync(b => b.BookId == bookId, Token);
            Assert.Equal("Fr" + ComposedA + "n", book.Title);
            Assert.Equal("Sk" + ComposedA + "p", book.Comments);
            Assert.Equal(ComposedA + "sa Larsson", (await db.People.SingleAsync(p => p.PersonId == personId, Token)).DisplayName);
            Assert.Equal("Fr" + ComposedA + "n Bok", (await db.Publishers.SingleAsync(p => p.PublisherId == publisherId, Token)).Name);
            Assert.Equal("M" + ComposedA + "ns", (await db.Borrowers.SingleAsync(b => b.BorrowerId == borrowerId, Token)).FirstName);
            Assert.Equal("Fr" + ComposedA + "n", (await db.Books.SingleAsync(b => b.BookId == untouchedBookId, Token)).Title);
        }
        Assert.Equal(
            [
                new NormalizedColumn("Book", "Comments", 1),
                new NormalizedColumn("Book", "Title", 1),
                new NormalizedColumn("Borrower", "FirstName", 1),
                new NormalizedColumn("Person", "DisplayName", 1),
                new NormalizedColumn("Publisher", "Name", 1),
            ],
            result.Columns.OrderBy(c => c.Table, StringComparer.Ordinal).ThenBy(c => c.Column, StringComparer.Ordinal));
        Assert.Empty(result.Merged);
        Assert.Empty(result.LeftAsIs);
        Assert.True(result.ChangedAnything);
    }

    [Fact]
    public async Task AComposedLibrary_IsLeftAsItWas()
    {
        SkipUnlessAvailable();
        await using (var db = await Factory.CreateDbContextAsync(Token))
        {
            db.Books.Add(new Book { Title = "Fr" + ComposedA + "n" });
            await db.SaveChangesAsync(Token);
        }

        var result = await Pass.RunAsync(Token);

        Assert.False(result.ChangedAnything);
        Assert.Empty(result.Columns);
    }

    [Fact]
    public async Task ADecomposedPublisherNamedLikeAComposedOne_IsMergedIntoIt()
    {
        SkipUnlessCollisionsCanExist();
        var (composedId, decomposedId) = await AddPublisherPairAsync(
            "Fr" + ComposedA + "n Bok", "Fr" + DecomposedA + "n Bok", composedFirst: false);
        int firstBookId, secondBookId;
        await using (var db = await Factory.CreateDbContextAsync(Token))
        {
            var first = new Book { Title = "Ett", PublisherId = composedId };
            var second = new Book { Title = "Tv" + ComposedA, PublisherId = decomposedId };
            db.Books.AddRange(first, second);
            await db.SaveChangesAsync(Token);
            (firstBookId, secondBookId) = (first.BookId, second.BookId);
        }

        var result = await Pass.RunAsync(Token);

        await using (var db = await Factory.CreateDbContextAsync(Token))
        {
            var publisher = Assert.Single(await db.Publishers
                .Where(p => p.PublisherId == composedId || p.PublisherId == decomposedId).ToListAsync(Token));
            Assert.Equal(composedId, publisher.PublisherId);
            Assert.Equal("Fr" + ComposedA + "n Bok", publisher.Name);
            Assert.All(
                await db.Books.Where(b => b.BookId == firstBookId || b.BookId == secondBookId).ToListAsync(Token),
                book => Assert.Equal(composedId, book.PublisherId));
        }
        Assert.Equal([new NormalizationCollision("Publisher", "Fr" + ComposedA + "n Bok")], result.Merged);
        Assert.Empty(result.Columns);
    }

    [Fact]
    public async Task TwoDecomposedNamesWithNoComposedOne_KeepTheLowerKey_Composed()
    {
        SkipUnlessCollisionsCanExist();
        int lowerId, higherId;
        await using (var db = await Factory.CreateDbContextAsync(Token))
        {
            var lower = new Series { Name = "placeholder one" };
            var higher = new Series { Name = "placeholder two" };
            db.Series.Add(lower);
            await db.SaveChangesAsync(Token);
            db.Series.Add(higher);
            await db.SaveChangesAsync(Token);
            (lowerId, higherId) = (lower.SeriesId, higher.SeriesId);
            // The Angstrom sign and "A" with a combining ring above are different strings, neither composed, that
            // both compose to an A with a ring above.
            await db.Series.Where(x => x.SeriesId == lowerId)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.Name, "\u212Bsa"), Token);
            await db.Series.Where(x => x.SeriesId == higherId)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.Name, "A\u030Asa"), Token);
        }

        var result = await Pass.RunAsync(Token);

        await using (var db = await Factory.CreateDbContextAsync(Token))
        {
            var series = Assert.Single(await db.Series
                .Where(x => x.SeriesId == lowerId || x.SeriesId == higherId).ToListAsync(Token));
            Assert.Equal(lowerId, series.SeriesId);
            Assert.Equal("\u00C5sa", series.Name);
        }
        Assert.Single(result.Merged);
    }

    [Fact]
    public async Task ACollisionInATableWithNoMerge_IsLeftAsItWas_AndNamed()
    {
        SkipUnlessCollisionsCanExist();
        int composedId, decomposedId, bookId;
        await using (var db = await Factory.CreateDbContextAsync(Token))
        {
            var composed = new Format { Name = "Kart" + ComposedA + "ng" };
            var decomposed = new Format { Name = "placeholder" };
            db.Formats.AddRange(composed, decomposed);
            var book = new Book { Title = "placeholder" };
            db.Books.Add(book);
            await db.SaveChangesAsync(Token);
            (composedId, decomposedId, bookId) = (composed.FormatId, decomposed.FormatId, book.BookId);
            await db.Formats.Where(f => f.FormatId == decomposedId)
                .ExecuteUpdateAsync(s => s.SetProperty(f => f.Name, "Kart" + DecomposedA + "ng"), Token);
            await db.Books.Where(b => b.BookId == bookId)
                .ExecuteUpdateAsync(s => s.SetProperty(b => b.Title, "Fr" + DecomposedA + "n"), Token);
        }

        var result = await Pass.RunAsync(Token);

        await using (var db = await Factory.CreateDbContextAsync(Token))
        {
            Assert.Equal("Kart" + DecomposedA + "ng", (await db.Formats.SingleAsync(f => f.FormatId == decomposedId, Token)).Name);
            Assert.Equal("Kart" + ComposedA + "ng", (await db.Formats.SingleAsync(f => f.FormatId == composedId, Token)).Name);
            Assert.Equal("Fr" + ComposedA + "n", (await db.Books.SingleAsync(b => b.BookId == bookId, Token)).Title);
        }
        Assert.Equal([new NormalizationCollision("Format", "Kart" + ComposedA + "ng")], result.LeftAsIs);
        Assert.Equal([new NormalizedColumn("Book", "Title", 1)], result.Columns);
    }

    [Fact]
    public async Task ADismissedCleanupProposalThatCollides_IsDropped_Unreported()
    {
        SkipUnlessCollisionsCanExist();
        int keptId;
        await using (var db = await Factory.CreateDbContextAsync(Token))
        {
            var person = new Person { DisplayName = "Anna", SortName = "Anna" };
            db.People.Add(person);
            await db.SaveChangesAsync(Token);
            var kept = new PersonCleanupIgnore { PersonId = person.PersonId, Kind = "Rename", ProposedContent = ComposedA + "sa" };
            var duplicate = new PersonCleanupIgnore { PersonId = person.PersonId, Kind = "Rename", ProposedContent = "placeholder" };
            db.PersonCleanupIgnores.AddRange(kept, duplicate);
            await db.SaveChangesAsync(Token);
            keptId = kept.PersonCleanupIgnoreId;
            await db.PersonCleanupIgnores.Where(i => i.PersonCleanupIgnoreId == duplicate.PersonCleanupIgnoreId)
                .ExecuteUpdateAsync(s => s.SetProperty(i => i.ProposedContent, DecomposedA + "sa"), Token);
        }

        var result = await Pass.RunAsync(Token);

        await using (var db = await Factory.CreateDbContextAsync(Token))
            Assert.Equal(keptId, Assert.Single(await db.PersonCleanupIgnores.ToListAsync(Token)).PersonCleanupIgnoreId);
        Assert.Empty(result.Merged);
        Assert.Empty(result.LeftAsIs);
    }

    [Fact]
    public async Task PeopleWhoseNamesDifferOnlyInComposition_AreBothKept()
    {
        SkipUnlessAvailable();
        await using (var db = await Factory.CreateDbContextAsync(Token))
        {
            var composed = new Person { DisplayName = ComposedA + "sa Larsson", SortName = "Larsson, " + ComposedA + "sa" };
            var decomposed = new Person { DisplayName = "placeholder", SortName = "Larsson, " + ComposedA + "sa" };
            db.People.AddRange(composed, decomposed);
            await db.SaveChangesAsync(Token);
            await db.People.Where(p => p.PersonId == decomposed.PersonId)
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.DisplayName, DecomposedA + "sa Larsson"), Token);
        }

        await Pass.RunAsync(Token);

        await using (var db = await Factory.CreateDbContextAsync(Token))
            Assert.Equal(
                [ComposedA + "sa Larsson", ComposedA + "sa Larsson"],
                await db.People.Select(p => p.DisplayName).ToListAsync(Token));
    }

    [Fact]
    public async Task AFailure_LeavesTheLibraryAsItWas_MergesIncluded()
    {
        SkipUnlessCollisionsCanExist();
        var (composedPublisherId, decomposedPublisherId) = await AddPublisherPairAsync(
            "Fr" + ComposedA + "n Bok", "Fr" + DecomposedA + "n Bok", composedFirst: true);
        await using (var db = await Factory.CreateDbContextAsync(Token))
        {
            // Two ISBNs that compose to the same value: the book's unique ISBN index has no merge, so the save fails.
            var first = new Book { Title = "Ett", Isbn = ComposedA + "1" };
            var second = new Book { Title = "Tv" + ComposedA, Isbn = "placeholder" };
            db.Books.AddRange(first, second);
            await db.SaveChangesAsync(Token);
            await db.Books.Where(b => b.BookId == second.BookId)
                .ExecuteUpdateAsync(s => s.SetProperty(b => b.Isbn, DecomposedA + "1"), Token);
        }

        await Assert.ThrowsAnyAsync<DbUpdateException>(() => Pass.RunAsync(Token));

        await using (var db = await Factory.CreateDbContextAsync(Token))
        {
            Assert.Equal(2, await db.Publishers
                .CountAsync(p => p.PublisherId == composedPublisherId || p.PublisherId == decomposedPublisherId, Token));
            Assert.Equal("Fr" + DecomposedA + "n Bok", (await db.Publishers.SingleAsync(p => p.PublisherId == decomposedPublisherId, Token)).Name);
            Assert.Contains(DecomposedA + "1", await db.Books.Select(b => b.Isbn).ToListAsync(Token));
        }
    }

    [Fact]
    public async Task TwoComposedCategoriesOfOneName_AreNotMerged_WhenADecomposedOneIs()
    {
        SkipUnlessAvailable();
        int firstId, secondId, decomposedId;
        await using (var db = await Factory.CreateDbContextAsync(Token))
        {
            var first = new Category { Name = "Sk" + ComposedA + "p" };
            var second = new Category { Name = "Sk" + ComposedA + "p" };
            var decomposed = new Category { Name = "placeholder" };
            foreach (var category in new[] { first, second, decomposed })
            {
                db.Categories.Add(category);
                await db.SaveChangesAsync(Token);
            }
            (firstId, secondId, decomposedId) = (first.CategoryId, second.CategoryId, decomposed.CategoryId);
            await db.Categories.Where(c => c.CategoryId == decomposedId)
                .ExecuteUpdateAsync(s => s.SetProperty(c => c.Name, "Sk" + DecomposedA + "p"), Token);
        }

        var result = await Pass.RunAsync(Token);

        await using (var db = await Factory.CreateDbContextAsync(Token))
            Assert.Equal([firstId, secondId], await db.Categories
                .Where(c => c.CategoryId == firstId || c.CategoryId == secondId || c.CategoryId == decomposedId)
                .OrderBy(c => c.CategoryId).Select(c => c.CategoryId).ToListAsync(Token));
        Assert.Equal([new NormalizationCollision("Category", "Sk" + ComposedA + "p")], result.Merged);
    }

    [Fact]
    public async Task WhenTheDefaultCollectionIsMergedAway_TheDefaultIsTheOneItWasMergedInto()
    {
        SkipUnlessCollisionsCanExist();
        int composedId;
        await using (var db = await Factory.CreateDbContextAsync(Token))
        {
            var composed = new Collection { Name = "Sk" + ComposedA + "p", SortOrder = 90 };
            var decomposed = new Collection { Name = "placeholder", SortOrder = 91 };
            db.Collections.AddRange(composed, decomposed);
            await db.SaveChangesAsync(Token);
            composedId = composed.CollectionId;
            await db.Collections.Where(c => c.CollectionId == decomposed.CollectionId)
                .ExecuteUpdateAsync(s => s.SetProperty(c => c.Name, "Sk" + DecomposedA + "p"), Token);
            await new LookupService(Factory).SetAsync(
                "DefaultCollectionId", decomposed.CollectionId.ToString(CultureInfo.InvariantCulture), Token);
        }

        await Pass.RunAsync(Token);

        Assert.Equal(composedId.ToString(CultureInfo.InvariantCulture),
            await new LookupService(Factory).GetAsync("DefaultCollectionId", Token));
    }

    [Fact]
    public async Task ARestoredLibrary_HoldsItsTextAsTheArchiveDoes()
    {
        SkipUnlessAvailable();
        int bookId;
        await using (var db = await Factory.CreateDbContextAsync(Token))
        {
            var book = new Book { Title = "placeholder" };
            db.Books.Add(book);
            await db.SaveChangesAsync(Token);
            bookId = book.BookId;
            await db.Books.Where(b => b.BookId == bookId)
                .ExecuteUpdateAsync(s => s.SetProperty(b => b.Title, "Fr" + DecomposedA + "n"), Token);
        }

        await BackUpAndRestoreAsync();

        await using (var db = await Factory.CreateDbContextAsync(Token))
            Assert.Equal("Fr" + DecomposedA + "n", (await db.Books.SingleAsync(b => b.BookId == bookId, Token)).Title);
    }

    [Fact]
    public async Task ALibraryWithTwoNamesThatDifferOnlyInComposition_IsRestoredWithBoth()
    {
        SkipUnlessCollisionsCanExist();
        var (composedId, decomposedId) = await AddPublisherPairAsync(
            "Fr" + ComposedA + "n Bok", "Fr" + DecomposedA + "n Bok", composedFirst: true);

        await BackUpAndRestoreAsync();

        await using var db = await Factory.CreateDbContextAsync(Token);
        Assert.Equal("Fr" + ComposedA + "n Bok", (await db.Publishers.SingleAsync(p => p.PublisherId == composedId, Token)).Name);
        Assert.Equal("Fr" + DecomposedA + "n Bok", (await db.Publishers.SingleAsync(p => p.PublisherId == decomposedId, Token)).Name);
    }

    private async Task BackUpAndRestoreAsync()
    {
        var backup = new BackupService(Factory, _services!.GetRequiredService<AppSettings>(), new LookupService(Factory),
            _services!.GetRequiredService<IDataChangeTracker>(), _services!.GetRequiredService<IBackupStrategy>());
        var folder = TestTemp.NewPath(".archives");
        Directory.CreateDirectory(folder);
        try
        {
            var archive = await backup.BackupCsvArchiveAsync(folder, Token, explicitFileName: "library.zip");
            var result = await new CsvArchiveRestoreService(Factory, _services!.GetRequiredService<IIdentitySequenceResync>(), backup)
                .RestoreAsync(archive, folder, ct: Token);
            Assert.True(result.Data.AllCountsMatch, $"failed at {result.Data.FailedTable}: {result.Data.ErrorMessage}");
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    private async Task<(int ComposedId, int DecomposedId)> AddPublisherPairAsync(
        string composedName, string decomposedName, bool composedFirst)
    {
        await using var db = await Factory.CreateDbContextAsync(Token);
        var composed = new Publisher { Name = composedName };
        var decomposed = new Publisher { Name = "placeholder" };
        // The order sets which gets the lower key, so a test can show the composed row wins either way.
        foreach (var publisher in composedFirst ? new[] { composed, decomposed } : [decomposed, composed])
        {
            db.Publishers.Add(publisher);
            await db.SaveChangesAsync(Token);
        }
        await db.Publishers.Where(p => p.PublisherId == decomposed.PublisherId)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.Name, decomposedName), Token);
        return (composed.PublisherId, decomposed.PublisherId);
    }
}
