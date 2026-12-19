using BookDB.Data.Sqlite;
using System;
using System.Collections.Generic;
using System.Data.Common;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using BookDB.Data.DbContexts;
using BookDB.Logic.Books;
using BookDB.Models;
using BookDB.Models.Entities;
using BookDB.Models.Enums;
using DbUp;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage;
using Xunit;
using BookDB.TestSupport;

namespace BookDB.Logic.Tests.Books;

/// <summary>
/// Uses a real temp-file SQLite database so FTS5 is available (in-memory SQLite
/// does not support the FTS5 module). DbUp runs all migrations before each test.
/// </summary>
public sealed class BookServiceTests : IDisposable
{
    private readonly string _dbPath;
    private readonly string _connectionString;
    private readonly TestBookDbContextFactory _factory;
    private readonly BookService _sut;
    private readonly BookSearchService _searchSut;

    public BookServiceTests()
    {
        _dbPath = Path.Combine(TestTemp.Root, $"bookdb_test_{Guid.NewGuid():N}.db");
        _connectionString = $"Data Source={_dbPath}";

        // Run all migrations (V001–V005) via DbUp using same pattern as DatabaseStartupService
        var upgrader = SqliteExtensions.SqliteDatabase(DeployChanges.To, _connectionString)
            .WithScriptsEmbeddedInAssembly(
                Assembly.GetAssembly(typeof(BookDB.Data.Sqlite.SqliteDbUpRunner))!,
                name => name.Contains(".Migrations."))
            .LogToNowhere()
            .Build();

        var result = upgrader.PerformUpgrade();
        if (!result.Successful)
            throw new InvalidOperationException($"DbUp migration failed: {result.Error}");

        var options = new DbContextOptionsBuilder<BookDbContext>()
            .UseBookDbSqlite(_connectionString)
            .UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking)
            .Options;

        _factory = new TestBookDbContextFactory(options);
        _sut = new BookService(_factory);
        _searchSut = new BookSearchService(_factory, new BookDB.Data.Sqlite.SqliteBookSearchProvider(_factory));
    }

    public void Dispose()
    {
        // Give SQLite a chance to release the file
        SqliteTestDatabase.Delete(_dbPath);
    }

    // ---------------------------------------------------------------------------
    // CRUD
    // ---------------------------------------------------------------------------

    [Fact]
    public async Task AddBook_SetsBookIdAndTimestamps()
    {
        var book = new Book { Title = "Test" };
        var added = await _sut.AddBookAsync(book, TestContext.Current.CancellationToken);

        Assert.True(added.BookId > 0);
        Assert.NotEqual(default, added.Added);
        Assert.NotEqual(default, added.Updated);
    }

    [Fact]
    public async Task GetBookById_ReturnsWithNavigationProperties()
    {
        // Seed a publisher
        await using var setup = await _factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        var publisher = new Publisher { Name = "O'Reilly" };
        setup.Publishers.Add(publisher);
        await setup.SaveChangesAsync(TestContext.Current.CancellationToken);

        var book = new Book { Title = "Nav Test", PublisherId = publisher.PublisherId };
        await _sut.AddBookAsync(book, TestContext.Current.CancellationToken);

        var retrieved = await _sut.GetBookByIdAsync(book.BookId, TestContext.Current.CancellationToken);

        Assert.NotNull(retrieved);
        Assert.NotNull(retrieved!.Publisher);
        Assert.Equal("O'Reilly", retrieved.Publisher!.Name);
    }

    [Fact]
    public async Task GetBooksForCollections_FiltersCorrectly()
    {
        await using var setup = await _factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        var c1 = new Collection { Name = "FilterC1", SortOrder = 90 };
        var c2 = new Collection { Name = "FilterC2", SortOrder = 91 };
        setup.Collections.Add(c1);
        setup.Collections.Add(c2);
        await setup.SaveChangesAsync(TestContext.Current.CancellationToken);

        await _sut.AddBookAsync(new Book { Title = "Book A", CollectionId = c1.CollectionId }, TestContext.Current.CancellationToken);
        await _sut.AddBookAsync(new Book { Title = "Book B", CollectionId = c2.CollectionId }, TestContext.Current.CancellationToken);

        var rows = await _sut.GetBooksForCollectionsAsync(new HashSet<int> { c1.CollectionId }, TestContext.Current.CancellationToken);

        Assert.Single(rows);
        Assert.Equal("Book A", rows[0].Title);
    }

    [Fact]
    public async Task GetBooksAsync_ShowsUncategorizedBooksOnlyWhenTheSentinelIsSelected()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var setup = await _factory.CreateDbContextAsync(ct);
        var c1 = new Collection { Name = "UncatC1", SortOrder = 92 };
        setup.Collections.Add(c1);
        await setup.SaveChangesAsync(ct);

        await _sut.AddBookAsync(new Book { Title = "In collection", CollectionId = c1.CollectionId }, ct);
        await _sut.AddBookAsync(new Book { Title = "Orphan", CollectionId = null }, ct);

        async Task<List<string>> TitlesFor(params int[] ids)
        {
            var (books, _, _) = await _sut.GetBooksAsync(
                new HashSet<int>(ids), null, null, null, true, 0, 100, ct: ct);
            return books.Select(b => b.Title).OrderBy(t => t).ToList();
        }

        // Only the real collection selected -> the orphan is filtered out.
        Assert.Equal(new[] { "In collection" }, await TitlesFor(c1.CollectionId));
        // Only Uncategorized selected -> just the orphan.
        Assert.Equal(new[] { "Orphan" }, await TitlesFor(CollectionFilter.Uncategorized));
        // Both selected -> both books.
        Assert.Equal(new[] { "In collection", "Orphan" }, await TitlesFor(c1.CollectionId, CollectionFilter.Uncategorized));
    }

    [Fact]
    public async Task UpdateBook_PersistsChanges()
    {
        await _sut.AddBookAsync(new Book { Title = "Original" }, TestContext.Current.CancellationToken);

        // Re-load and modify within the same context
        await using var db = await _factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        var loaded = await db.Books.FirstAsync(TestContext.Current.CancellationToken);
        loaded.Title = "Updated";
        db.Books.Update(loaded);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var reloaded = await _sut.GetBookByIdAsync(loaded.BookId, TestContext.Current.CancellationToken);
        Assert.Equal("Updated", reloaded!.Title);
    }

    [Fact]
    public async Task DeleteBooks_RemovesMultiple()
    {
        var b1 = await _sut.AddBookAsync(new Book { Title = "Del1" }, TestContext.Current.CancellationToken);
        var b2 = await _sut.AddBookAsync(new Book { Title = "Del2" }, TestContext.Current.CancellationToken);
        _ = await _sut.AddBookAsync(new Book { Title = "Keep" }, TestContext.Current.CancellationToken);

        await _sut.DeleteBooksAsync([b1.BookId, b2.BookId], TestContext.Current.CancellationToken);

        await using var db = await _factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        var remaining = await db.Books.ToListAsync(TestContext.Current.CancellationToken);
        Assert.Single(remaining);
        Assert.Equal("Keep", remaining[0].Title);
    }

    [Fact]
    public async Task DeleteBooks_RemovesBookWithLoanHistory()
    {
        var book = await _sut.AddBookAsync(new Book { Title = "Loaned" }, TestContext.Current.CancellationToken);

        await using (var seed = await _factory.CreateDbContextAsync(TestContext.Current.CancellationToken))
        {
            var borrower = new Borrower { StatusId = 0, FirstName = "Reader" };
            seed.Borrowers.Add(borrower);
            await seed.SaveChangesAsync(TestContext.Current.CancellationToken);
            seed.Loans.Add(new Loan
            {
                BookId = book.BookId,
                BorrowerId = borrower.BorrowerId,
                LoanedDate = DateTime.UtcNow.AddDays(-30),
                ReturnedDate = DateTime.UtcNow.AddDays(-1),
            });
            await seed.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        // Loan.BookId is ON DELETE RESTRICT; deleting the book must remove its loan rows first.
        await _sut.DeleteBooksAsync([book.BookId], TestContext.Current.CancellationToken);

        await using var db = await _factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        Assert.Empty(await db.Books.ToListAsync(TestContext.Current.CancellationToken));
        Assert.Empty(await db.Loans.ToListAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task DeleteBooks_TakesItsVolumesChaptersAndChapterPeopleLinks_AndKeepsThePerson()
    {
        var ct = TestContext.Current.CancellationToken;
        var book = await _sut.AddBookAsync(new Book { Title = "Anthology" }, ct);
        int personId;
        await using (var seed = await _factory.CreateDbContextAsync(ct))
        {
            var person = new Person { DisplayName = "Ada Lovelace", SortName = "Lovelace, Ada" };
            seed.People.Add(person);
            await seed.SaveChangesAsync(ct);
            personId = person.PersonId;
            var roleId = await seed.ContributorRoles.Select(r => r.ContributorRoleId).FirstAsync(ct);
            var chapter = new BookChapter { ChapterNumber = 1, Title = "Notes" };
            chapter.Contributors.Add(new BookChapterContributor { PersonId = personId, ContributorRoleId = roleId });
            seed.BookVolumes.Add(new BookVolume { BookId = book.BookId, VolumeNumber = 1, Chapters = { chapter } });
            await seed.SaveChangesAsync(ct);
        }

        await _sut.DeleteBooksAsync([book.BookId], ct);

        await using var db = await _factory.CreateDbContextAsync(ct);
        Assert.Equal(0, await db.BookVolumes.CountAsync(ct));
        Assert.Equal(0, await db.BookChapters.CountAsync(ct));
        Assert.Equal(0, await db.BookChapterContributors.CountAsync(ct));
        Assert.True(await db.People.AnyAsync(p => p.PersonId == personId, ct));
    }

    [Fact]
    public async Task DuplicateBook_CreatesNewWithFreshId()
    {
        var original = await _sut.AddBookAsync(new Book { Title = "Dup" }, TestContext.Current.CancellationToken);

        var dup = await _sut.DuplicateBookAsync(original.BookId, ct: TestContext.Current.CancellationToken);

        Assert.NotEqual(original.BookId, dup.BookId);
        Assert.Equal("Dup", dup.Title);
        // Fresh timestamps (dup.Added >= original.Added)
        Assert.True(dup.Added >= original.Added);
    }

    // What a duplicate leaves out: the original record's identifiers, that copy's history, the market snapshot.
    private static readonly string[] LeftOutOfADuplicate =
    [
        nameof(Book.Isbn), nameof(Book.Barcode), nameof(Book.UserNumber), nameof(Book.AmazonAsin), nameof(Book.ExternalId),
        nameof(Book.ReadCount), nameof(Book.DateLastRead), nameof(Book.SalePrice), nameof(Book.SalePriceCurrency),
        nameof(Book.SaleDate), nameof(Book.BuyerWaiting), nameof(Book.ItemValue), nameof(Book.ValuationDate),
        nameof(Book.AmazonNewValue), nameof(Book.AmazonUsedValue), nameof(Book.AmazonCollectibleValue),
        nameof(Book.AmazonNewCount), nameof(Book.AmazonUsedCount), nameof(Book.AmazonCollectibleCount), nameof(Book.SalesRank),
    ];

    [Fact]
    public async Task DuplicateBook_CopiesEveryField_ButTheOriginalsIdentifiersHistoryAndMarketSnapshot()
    {
        var ct = TestContext.Current.CancellationToken;
        int originalId;
        IReadOnlyList<Microsoft.EntityFrameworkCore.Metadata.IProperty> columns;
        await using (var seed = await _factory.CreateDbContextAsync(ct))
        {
            var book = new Book { Title = "Template" };
            columns = seed.Model.FindEntityType(typeof(Book))!.GetProperties().Where(p => !p.IsKey()).ToList();
            foreach (var column in columns.Where(c => c.IsForeignKey()))
            {
                // Each reference gets a row of its own, so every foreign key holds a distinct, valid id.
                var navigation = column.GetContainingForeignKeys().Single().DependentToPrincipal!;
                var principal = Activator.CreateInstance(navigation.ClrType)!;
                navigation.ClrType.GetProperty("Name")?.SetValue(principal, $"{column.Name} row");
                navigation.PropertyInfo!.SetValue(book, principal);
            }
            foreach (var column in columns.Where(c => !c.IsForeignKey() && c.Name != nameof(Book.Title)))
                column.PropertyInfo!.SetValue(book, NonDefaultValue(column));
            seed.Books.Add(book);
            await seed.SaveChangesAsync(ct);
            originalId = book.BookId;
        }

        var before = DateTime.UtcNow.AddSeconds(-1);
        var dup = await _sut.DuplicateBookAsync(originalId, "Copy: ", ct);

        await using var db = await _factory.CreateDbContextAsync(ct);
        var original = await db.Books.SingleAsync(b => b.BookId == originalId, ct);
        var copy = await db.Books.SingleAsync(b => b.BookId == dup.BookId, ct);
        Assert.NotEqual(originalId, copy.BookId);
        Assert.Equal("Copy: Template", copy.Title);
        Assert.Equal(1, copy.Copies);
        Assert.True(copy.Added >= before && copy.Updated >= before);
        foreach (var column in columns.Where(c => c.Name is not (nameof(Book.Title) or nameof(Book.Copies) or nameof(Book.Added) or nameof(Book.Updated))))
        {
            var originalValue = column.PropertyInfo!.GetValue(original);
            var copyValue = column.PropertyInfo.GetValue(copy);
            Assert.True(!Equals(originalValue, DefaultOf(column.ClrType)), $"the original's {column.Name} was left at its default");
            if (LeftOutOfADuplicate.Contains(column.Name))
                Assert.True(Equals(copyValue, DefaultOf(column.ClrType)), $"{column.Name} was copied: {copyValue}");
            else
                Assert.True(Equals(originalValue, copyValue), $"{column.Name} was not copied: {originalValue} became {copyValue}");
        }
    }

    [Fact]
    public async Task DuplicateBook_CopiesEveryColumnOfItsContents_ButAChaptersReadCount()
    {
        var ct = TestContext.Current.CancellationToken;
        var book = await _sut.AddBookAsync(new Book { Title = "Template" }, ct);
        await using (var seed = await _factory.CreateDbContextAsync(ct))
        {
            var chapter = new BookChapter { Rating = new Rating { Name = "Chapter rating", NumericValue = 4 } };
            var volume = new BookVolume { BookId = book.BookId, Chapters = { chapter } };
            foreach (var entity in new object[] { volume, chapter })
                foreach (var column in ContentColumns(seed, entity.GetType()).Where(c => !c.IsForeignKey()))
                    column.PropertyInfo!.SetValue(entity, NonDefaultValue(column));
            seed.BookVolumes.Add(volume);
            await seed.SaveChangesAsync(ct);
        }

        var duplicate = await _sut.DuplicateBookAsync(book.BookId, ct: ct);

        var original = Assert.Single(await _sut.GetBookContentsAsync(book.BookId, ct));
        var copy = Assert.Single(await _sut.GetBookContentsAsync(duplicate.BookId, ct));
        await using var db = await _factory.CreateDbContextAsync(ct);
        foreach (var (from, to) in new (object, object)[] { (original, copy), (original.Chapters.Single(), copy.Chapters.Single()) })
        {
            foreach (var column in ContentColumns(db, from.GetType()))
            {
                var originalValue = column.PropertyInfo!.GetValue(from);
                Assert.True(!Equals(originalValue, DefaultOf(column.ClrType)), $"the original's {column.Name} was left at its default");
                Assert.Equal(column.Name == nameof(BookChapter.ReadCount) ? 0 : originalValue, column.PropertyInfo.GetValue(to));
            }
        }
    }

    [Fact]
    public async Task DuplicateBook_CopiesEveryColumnOfItsImages_ButWhenTheyWereAdded()
    {
        var ct = TestContext.Current.CancellationToken;
        var book = await _sut.AddBookAsync(new Book { Title = "Template" }, ct);
        await using (var seed = await _factory.CreateDbContextAsync(ct))
        {
            seed.BookImages.Add(new BookImage
            {
                BookId = book.BookId, ImageData = [0x89, 0x50, 0x4E, 0x47], MimeType = "image/png", IsPrimary = true,
                DisplayOrder = 3, BookImageTypeId = BookImageTypeId.BackCover, Added = new DateTime(2020, 1, 2),
            });
            await seed.SaveChangesAsync(ct);
        }

        var duplicate = await _sut.DuplicateBookAsync(book.BookId, ct: ct);

        await using var db = await _factory.CreateDbContextAsync(ct);
        var original = await db.BookImages.SingleAsync(image => image.BookId == book.BookId, ct);
        var copy = await db.BookImages.SingleAsync(image => image.BookId == duplicate.BookId, ct);
        foreach (var column in db.Model.FindEntityType(typeof(BookImage))!.GetProperties()
            .Where(column => !column.IsKey() && column.Name is not (nameof(BookImage.BookId) or nameof(BookImage.Added))))
        {
            var originalValue = column.PropertyInfo!.GetValue(original);
            Assert.True(!Equals(originalValue, DefaultOf(column.ClrType)), $"the original's {column.Name} was left at its default");
            Assert.Equal(originalValue, column.PropertyInfo.GetValue(copy));
        }
        Assert.Equal((await db.Books.SingleAsync(stored => stored.BookId == duplicate.BookId, ct)).Added, copy.Added);
    }

    // The columns that hold something of the volume's or chapter's own: not its key, nor the row it belongs to.
    private static IEnumerable<Microsoft.EntityFrameworkCore.Metadata.IProperty> ContentColumns(BookDbContext db, Type entity) =>
        db.Model.FindEntityType(entity)!.GetProperties()
            .Where(column => !column.IsKey() && column.Name is not (nameof(BookVolume.BookId) or nameof(BookChapter.BookVolumeId)));

    [Fact]
    public async Task ADuplicateThatFailsPartway_LeavesNoBookBehind()
    {
        var ct = TestContext.Current.CancellationToken;
        var book = await _sut.AddBookWithContributorsAsync(new Book { Title = "Template" }, ["Ada Lovelace"], ct);
        await using (var db = await _factory.CreateDbContextAsync(ct))
            await db.Database.ExecuteSqlRawAsync(
                "CREATE TRIGGER RefuseCredits BEFORE INSERT ON BookContributor BEGIN SELECT RAISE(ABORT, 'refused'); END", ct);

        await Assert.ThrowsAsync<DbUpdateException>(() => _sut.DuplicateBookAsync(book.BookId, ct: ct));

        await using var check = await _factory.CreateDbContextAsync(ct);
        Assert.Equal(book.BookId, (await check.Books.SingleAsync(ct)).BookId);
    }

    [Fact]
    public async Task ANewBookWhoseCommitIsRetried_IsCreditedOnce()
    {
        var ct = TestContext.Current.CancellationToken;
        var service = new BookService(new TestBookDbContextFactory(RetryingOnce(new FirstCommitFails())));

        var book = await service.AddBookWithContributorsAsync(new Book { Title = "Retried" }, ["Ada Lovelace", "Tove Jansson"], ct);

        await using var check = await _factory.CreateDbContextAsync(ct);
        Assert.Equal(book.BookId, (await check.Books.SingleAsync(ct)).BookId);
        var credits = await check.BookContributors
            .Where(credit => credit.BookId == book.BookId)
            .OrderBy(credit => credit.SortOrder)
            .Select(credit => credit.Person!.DisplayName)
            .ToListAsync(ct);
        Assert.Equal(["Ada Lovelace", "Tove Jansson"], credits);
        Assert.Equal(2, await check.People.CountAsync(ct));
    }

    [Fact]
    public async Task ASaveWhoseCommitIsRetried_FindsItsOwnWrite_AndIsNotRefused()
    {
        var ct = TestContext.Current.CancellationToken;
        var added = await _sut.AddBookAsync(new Book { Title = "Saved" }, ct);
        var copy = (await _sut.GetBookByIdAsync(added.BookId, ct))!.CopyOfColumns();
        copy.Subtitle = "Retried";
        var commits = new FirstCommitLost();
        var service = new BookService(new TestBookDbContextFactory(RetryingOnce(commits)));

        await service.UpdateBookAsync(copy, ct);

        Assert.Equal(2, commits.Commits);
        await using var check = await _factory.CreateDbContextAsync(ct);
        var stored = await check.Books.SingleAsync(book => book.BookId == added.BookId, ct);
        Assert.Equal("Retried", stored.Subtitle);
        Assert.Equal(copy.Updated, stored.Updated);
    }

    private DbContextOptions<BookDbContext> RetryingOnce(IInterceptor commits)
    {
        var builder = new DbContextOptionsBuilder<BookDbContext>().UseBookDbSqlite(_connectionString);
        builder.UseSqlite(_connectionString, sqlite => sqlite.ExecutionStrategy(dependencies => new RetriesOnce(dependencies)));
        return builder
            .UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking)
            .AddInterceptors(commits)
            .Options;
    }

    /// <summary>Retries once, at once, on <see cref="LostCommitException"/>, as PostgreSQL's and MySQL's strategies do on a transient fault.</summary>
    private sealed class RetriesOnce(ExecutionStrategyDependencies dependencies)
        : ExecutionStrategy(dependencies, maxRetryCount: 1, maxRetryDelay: TimeSpan.Zero)
    {
        protected override bool ShouldRetryOn(Exception exception) => exception is LostCommitException;
    }

    private sealed class LostCommitException() : Exception("The first commit was lost.");

    /// <summary>Fails the first commit, after every statement of its attempt has run, so the rollback undoes them.</summary>
    private sealed class FirstCommitFails : DbTransactionInterceptor
    {
        private int _commits;

        public override ValueTask<InterceptionResult> TransactionCommittingAsync(
            DbTransaction transaction, TransactionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default) =>
            ++_commits == 1 ? throw new LostCommitException() : ValueTask.FromResult(result);
    }

    /// <summary>Commits the first transaction, then fails as if its acknowledgement had been lost.</summary>
    private sealed class FirstCommitLost : DbTransactionInterceptor
    {
        public int Commits { get; private set; }

        public override Task TransactionCommittedAsync(
            DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken = default) =>
            ++Commits == 1 ? throw new LostCommitException() : Task.CompletedTask;
    }

    private static object? DefaultOf(Type type) => type.IsValueType && Nullable.GetUnderlyingType(type) is null ? Activator.CreateInstance(type) : null;

    private static object NonDefaultValue(Microsoft.EntityFrameworkCore.Metadata.IProperty column)
    {
        var type = Nullable.GetUnderlyingType(column.ClrType) ?? column.ClrType;
        if (type == typeof(string)) return column.Name.EndsWith("Currency", StringComparison.Ordinal) ? "SEK" : $"{column.Name} value";
        if (type == typeof(int)) return 7;
        if (type == typeof(decimal)) return 12.5m;
        if (type == typeof(bool)) return true;
        if (type == typeof(DateTime)) return new DateTime(2020, 2, 3, 0, 0, 0, DateTimeKind.Utc);
        throw new InvalidOperationException($"No test value for {column.Name} of type {type}");
    }

    // ---------------------------------------------------------------------------
    // FTS5 Search
    // ---------------------------------------------------------------------------

    [Fact]
    public async Task FtsSearch_FindsByTitle()
    {
        await _sut.AddBookAsync(new Book { Title = "Hitchhiker" }, TestContext.Current.CancellationToken);
        await _sut.AddBookAsync(new Book { Title = "Other Book" }, TestContext.Current.CancellationToken);

        var ids = await _searchSut.SearchBookIdsAsync("Hitchhiker", TestContext.Current.CancellationToken);

        Assert.Single(ids);
    }

    [Fact]
    public async Task FtsSearch_FindsByKeywords()
    {
        await _sut.AddBookAsync(new Book { Title = "Sci-Fi", Keywords = "space travel" }, TestContext.Current.CancellationToken);
        await _sut.AddBookAsync(new Book { Title = "Fantasy" }, TestContext.Current.CancellationToken);

        var ids = await _searchSut.SearchBookIdsAsync("space", TestContext.Current.CancellationToken);

        Assert.Single(ids);
    }

    // ---------------------------------------------------------------------------
    // Facet Counts
    // ---------------------------------------------------------------------------

    [Fact]
    public async Task FacetCounts_ReturnsByFormat()
    {
        await using var setup = await _factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        var col = new Collection { Name = "FacetCol", SortOrder = 92 };
        setup.Collections.Add(col);
        // Use unique names to avoid collision with V002 seed data
        var hardcover = new Format { Name = "HardcoverTest" };
        var paperback = new Format { Name = "PaperbackTest" };
        setup.Formats.Add(hardcover);
        setup.Formats.Add(paperback);
        await setup.SaveChangesAsync(TestContext.Current.CancellationToken);

        await _sut.AddBookAsync(new Book { Title = "H1", CollectionId = col.CollectionId, FormatId = hardcover.FormatId }, TestContext.Current.CancellationToken);
        await _sut.AddBookAsync(new Book { Title = "H2", CollectionId = col.CollectionId, FormatId = hardcover.FormatId }, TestContext.Current.CancellationToken);
        await _sut.AddBookAsync(new Book { Title = "P1", CollectionId = col.CollectionId, FormatId = paperback.FormatId }, TestContext.Current.CancellationToken);

        var facets = await _searchSut.GetFacetCountsAsync(new HashSet<int> { col.CollectionId }, "Format", TestContext.Current.CancellationToken);

        Assert.Equal(2, facets.Count);
        var hc = facets.First(f => f.Name == "HardcoverTest");
        var pb = facets.First(f => f.Name == "PaperbackTest");
        Assert.Equal(2, hc.Count);
        Assert.Equal(1, pb.Count);
    }

    // ---------------------------------------------------------------------------
    // Bulk Edit
    // ---------------------------------------------------------------------------

    [Fact]
    public async Task BulkSetStatus_UpdatesMultiple()
    {
        await using var setup = await _factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        var status = new Status { Name = "Read" };
        setup.Statuses.Add(status);
        await setup.SaveChangesAsync(TestContext.Current.CancellationToken);

        var b1 = await _sut.AddBookAsync(new Book { Title = "Bulk1" }, TestContext.Current.CancellationToken);
        var b2 = await _sut.AddBookAsync(new Book { Title = "Bulk2" }, TestContext.Current.CancellationToken);
        var b3 = await _sut.AddBookAsync(new Book { Title = "Bulk3" }, TestContext.Current.CancellationToken);

        await _sut.BulkSetStatusAsync([b1.BookId, b2.BookId], status.StatusId, TestContext.Current.CancellationToken);

        await using var db = await _factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        var updated = await db.Books.Where(b => b.StatusId == status.StatusId).ToListAsync(TestContext.Current.CancellationToken);
        Assert.Equal(2, updated.Count);
        Assert.DoesNotContain(updated, b => b.BookId == b3.BookId);
    }

    // ---------------------------------------------------------------------------
    // SavedSearch
    // ---------------------------------------------------------------------------

    [Fact]
    public async Task SavedSearch_PersistAndRetrieve()
    {
        var search = new SavedSearch
        {
            Name = "My Search",
            QueryJson = "{\"facets\":{}}"
        };
        await _sut.AddSavedSearchAsync(search, TestContext.Current.CancellationToken);

        var all = await _sut.GetSavedSearchesAsync(TestContext.Current.CancellationToken);

        Assert.Single(all);
        Assert.Equal("My Search", all[0].Name);
        Assert.Equal("{\"facets\":{}}", all[0].QueryJson);
    }

    // ---------------------------------------------------------------------------
    // SearchByConditions
    // ---------------------------------------------------------------------------

    [Fact]
    public async Task SearchByConditions_TitleContains()
    {
        await _sut.AddBookAsync(new Book { Title = "Dragon Quest" }, TestContext.Current.CancellationToken);
        await _sut.AddBookAsync(new Book { Title = "Space Odyssey" }, TestContext.Current.CancellationToken);

        var conditions = new List<SearchCondition>
        {
            new(SearchField.Title, SearchOperator.Contains, "Dragon")
        };

        var ids = await _searchSut.SearchByConditionsAsync(conditions, "AND", TestContext.Current.CancellationToken);

        Assert.Single(ids);
    }

    [Fact]
    public async Task SearchByConditions_OrCombinator()
    {
        var b1 = await _sut.AddBookAsync(new Book { Title = "Alpha Book" }, TestContext.Current.CancellationToken);
        var b2 = await _sut.AddBookAsync(new Book { Title = "Beta Book" }, TestContext.Current.CancellationToken);
        await _sut.AddBookAsync(new Book { Title = "Gamma Book" }, TestContext.Current.CancellationToken);

        var conditions = new List<SearchCondition>
        {
            new(SearchField.Title, SearchOperator.Contains, "Alpha"),
            new(SearchField.Title, SearchOperator.Contains, "Beta")
        };

        var ids = await _searchSut.SearchByConditionsAsync(conditions, "OR", TestContext.Current.CancellationToken);

        Assert.Equal(2, ids.Count);
        Assert.Contains((long)b1.BookId, ids);
        Assert.Contains((long)b2.BookId, ids);
    }

    [Fact]
    public async Task SearchByConditions_NotContains_ExcludesMatchingTitles()
    {
        await _sut.AddBookAsync(new Book { Title = "Dragon Quest" }, TestContext.Current.CancellationToken);
        var keep = await _sut.AddBookAsync(new Book { Title = "Space Odyssey" }, TestContext.Current.CancellationToken);

        var conditions = new List<SearchCondition>
        {
            new(SearchField.Title, SearchOperator.NotContains, "Dragon")
        };

        var ids = await _searchSut.SearchByConditionsAsync(conditions, "AND", TestContext.Current.CancellationToken);

        Assert.Equal(new[] { (long)keep.BookId }, ids);
    }

    [Fact]
    public async Task SearchByConditions_NotEquals_ExcludesExactTitleMatch()
    {
        await _sut.AddBookAsync(new Book { Title = "Alpha" }, TestContext.Current.CancellationToken);
        var keep = await _sut.AddBookAsync(new Book { Title = "Alpha Two" }, TestContext.Current.CancellationToken);

        var conditions = new List<SearchCondition>
        {
            new(SearchField.Title, SearchOperator.NotEquals, "Alpha")
        };

        var ids = await _searchSut.SearchByConditionsAsync(conditions, "AND", TestContext.Current.CancellationToken);

        // "Alpha" is excluded; "Alpha Two" (different value) is kept.
        Assert.Equal(new[] { (long)keep.BookId }, ids);
    }

    [Fact]
    public async Task SearchByConditions_NotContains_ExcludesEmptyAndNullTextFields()
    {
        var keep = await _sut.AddBookAsync(new Book { Title = "A", Comments = "a useful note" }, TestContext.Current.CancellationToken);
        await _sut.AddBookAsync(new Book { Title = "B", Comments = "" }, TestContext.Current.CancellationToken);
        await _sut.AddBookAsync(new Book { Title = "C", Comments = null }, TestContext.Current.CancellationToken);

        var conditions = new List<SearchCondition>
        {
            new(SearchField.Comments, SearchOperator.NotContains, "xyz")
        };

        var ids = await _searchSut.SearchByConditionsAsync(conditions, "AND", TestContext.Current.CancellationToken);

        // Only the book that actually has comments (not containing "xyz") matches;
        // empty-string and null comment fields are excluded.
        Assert.Equal(new[] { (long)keep.BookId }, ids);
    }

    [Fact]
    public async Task SearchByConditions_NotContains_OnNavigationField_ExcludesBooksWithNoValue()
    {
        await using var setup = await _factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        var penguin = new Publisher { Name = "Penguin" };
        var other = new Publisher { Name = "Random House" };
        setup.Publishers.AddRange(penguin, other);
        await setup.SaveChangesAsync(TestContext.Current.CancellationToken);

        await _sut.AddBookAsync(new Book { Title = "Has Penguin", PublisherId = penguin.PublisherId }, TestContext.Current.CancellationToken);
        var otherPub = await _sut.AddBookAsync(new Book { Title = "Has Other", PublisherId = other.PublisherId }, TestContext.Current.CancellationToken);
        await _sut.AddBookAsync(new Book { Title = "No Publisher" }, TestContext.Current.CancellationToken);

        var conditions = new List<SearchCondition>
        {
            new(SearchField.Publisher, SearchOperator.NotContains, "Penguin")
        };

        var ids = await _searchSut.SearchByConditionsAsync(conditions, "AND", TestContext.Current.CancellationToken);

        // Excludes the Penguin book (matches) AND the book with no publisher (empty field):
        // only the book with a different, non-matching publisher remains.
        Assert.Equal(new[] { (long)otherPub.BookId }, ids);
    }

    // -----------------------------------------------------------------------
    // UpdateBookCategoriesAsync
    // -----------------------------------------------------------------------

    [Fact]
    public async Task UpdateBookCategoriesAsync_ReplacesExistingCategories()
    {
        var ct = TestContext.Current.CancellationToken;

        // Seed two categories
        await using var setup = await _factory.CreateDbContextAsync(ct);
        var cat1 = new Category { Name = "Fiction" };
        var cat2 = new Category { Name = "Fantasy" };
        setup.Categories.AddRange(cat1, cat2);
        await setup.SaveChangesAsync(ct);

        var book = await _sut.AddBookAsync(new Book { Title = "Test Book" }, ct);

        // Initially assign cat1
        await _sut.UpdateBookCategoriesAsync(book.BookId, [cat1.CategoryId], ct);

        // Now replace with cat2
        await _sut.UpdateBookCategoriesAsync(book.BookId, [cat2.CategoryId], ct);

        await using var db = await _factory.CreateDbContextAsync(ct);
        var cats = await db.BookCategories
            .Where(bc => bc.BookId == book.BookId)
            .ToListAsync(ct);
        Assert.Single(cats);
        Assert.Equal(cat2.CategoryId, cats[0].CategoryId);
    }

    [Fact]
    public async Task UpdateBookCategoriesAsync_EmptyList_ClearsAllCategories()
    {
        var ct = TestContext.Current.CancellationToken;

        await using var setup = await _factory.CreateDbContextAsync(ct);
        var cat = new Category { Name = "SciFi" };
        setup.Categories.Add(cat);
        await setup.SaveChangesAsync(ct);

        var book = await _sut.AddBookAsync(new Book { Title = "SciFi Book" }, ct);
        await _sut.UpdateBookCategoriesAsync(book.BookId, [cat.CategoryId], ct);

        // Clear all categories
        await _sut.UpdateBookCategoriesAsync(book.BookId, [], ct);

        await using var db = await _factory.CreateDbContextAsync(ct);
        var count = await db.BookCategories.CountAsync(bc => bc.BookId == book.BookId, ct);
        Assert.Equal(0, count);
    }

    [Fact]
    public async Task UpdateBookCategoriesAsync_MultipleCategories_PersistsAll()
    {
        var ct = TestContext.Current.CancellationToken;

        await using var setup = await _factory.CreateDbContextAsync(ct);
        var cat1 = new Category { Name = "Thriller" };
        var cat2 = new Category { Name = "Mystery" };
        var cat3 = new Category { Name = "Crime" };
        setup.Categories.AddRange(cat1, cat2, cat3);
        await setup.SaveChangesAsync(ct);

        var book = await _sut.AddBookAsync(new Book { Title = "Multi-Genre Book" }, ct);

        await _sut.UpdateBookCategoriesAsync(book.BookId, [cat1.CategoryId, cat2.CategoryId, cat3.CategoryId], ct);

        await using var db = await _factory.CreateDbContextAsync(ct);
        var catIds = await db.BookCategories
            .Where(bc => bc.BookId == book.BookId)
            .Select(bc => bc.CategoryId)
            .ToListAsync(ct);
        Assert.Equal(3, catIds.Count);
        Assert.Contains(cat1.CategoryId, catIds);
        Assert.Contains(cat2.CategoryId, catIds);
        Assert.Contains(cat3.CategoryId, catIds);
    }

    // ---------------------------------------------------------------------------
    // A condition the provider cannot build is an error
    // ---------------------------------------------------------------------------

    [Fact]
    public async Task EveryFieldWithEveryOperatorBuildsAndRuns()
    {
        var ct = TestContext.Current.CancellationToken;

        foreach (var field in Enum.GetValues<SearchField>())
        foreach (var op in Enum.GetValues<SearchOperator>())
        {
            var ids = await _searchSut.SearchByConditionsAsync([new SearchCondition(field, op, "anything")], "AND", ct);
            Assert.NotNull(ids);
        }
    }

    [Theory]
    [InlineData("AND")]
    [InlineData("OR")]
    public async Task AConditionTheProviderCannotBuildThrowsInsteadOfBeingSkipped(string combinator)
    {
        var ct = TestContext.Current.CancellationToken;
        var search = new BookSearchService(_factory, new NoPredicateProvider());

        await Assert.ThrowsAsync<NotSupportedException>(() => search.SearchByConditionsAsync(
            [new SearchCondition(SearchField.Title, SearchOperator.Contains, "x")], combinator, ct));
    }

    private sealed class NoPredicateProvider : BookDB.Data.Interfaces.IBookSearchProvider
    {
        public Task<IReadOnlyList<int>> SearchBookIdsAsync(string rawQuery, System.Threading.CancellationToken ct)
            => Task.FromResult<IReadOnlyList<int>>([]);

        public System.Linq.Expressions.Expression<Func<Book, bool>>? BuildTextPredicate(
            string field, SearchOperator op, string value) => null;

        public System.Linq.Expressions.Expression<Func<Book, bool>>? BuildRelationPredicate(
            SearchField field, SearchOperator op, string value) => null;
    }
}
