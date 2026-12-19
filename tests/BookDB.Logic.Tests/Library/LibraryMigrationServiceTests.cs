using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using BookDB.Data.DbContexts;
using BookDB.Data.Sqlite;
using BookDB.Logic.Library;
using BookDB.Models.Results;
using BookDB.Models.Entities;
using DbUp;
using Microsoft.EntityFrameworkCore;
using Xunit;
using BookDB.TestSupport;

namespace BookDB.Logic.Tests.Library;

/// <summary>
/// Exercises the migration engine SQLite→SQLite (the cross-provider SQLite↔Postgres round-trip and the
/// sequence-resync fresh-id behaviour are covered by the container-backed tests). Both stores use the real
/// DbUp schema, so FK order, the empty-target clear, count verification, and DateTime normalization are real.
/// </summary>
public sealed class LibraryMigrationServiceTests : IDisposable
{
    private readonly string _sourcePath;
    private readonly string _targetPath;
    private readonly TestBookDbContextFactory _source;
    private readonly TestBookDbContextFactory _target;

    public LibraryMigrationServiceTests()
    {
        _sourcePath = TempDbPath();
        _targetPath = TempDbPath();
        _source = BuildFactory(_sourcePath);
        _target = BuildFactory(_targetPath);
    }

    public void Dispose()
    {
        SqliteTestDatabase.Delete(_sourcePath);
        SqliteTestDatabase.Delete(_targetPath);
    }

    private static string TempDbPath() =>
        Path.Combine(TestTemp.Root, $"bookdb_migrate_{Guid.NewGuid():N}.db");

    private static TestBookDbContextFactory BuildFactory(string path)
    {
        var cs = $"Data Source={path}";
        var upgrader = SqliteExtensions.SqliteDatabase(DeployChanges.To, cs)
            .WithScriptsEmbeddedInAssembly(
                Assembly.GetAssembly(typeof(SqliteDbUpRunner))!,
                name => name.Contains(".Migrations."))
            .LogToNowhere()
            .Build();
        var result = upgrader.PerformUpgrade();
        if (!result.Successful)
            throw new InvalidOperationException($"DbUp migration failed: {result.Error}");

        var options = new DbContextOptionsBuilder<BookDbContext>().UseBookDbSqlite(cs).Options;
        return new TestBookDbContextFactory(options);
    }

    private static readonly byte[] CoverBytes = [0xFF, 0xD8, 0xFF, 0x01, 0x02];
    private static readonly DateTime BookAdded = new(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc);

    // The DbUp schema already seeds the lookup tables (Collection, Category, ContributorRole, BorrowerStatus,
    // BookImageType, …), so the seed only adds user data and references existing lookup rows by their ids.
    private async Task SeedSourceAsync()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = _source.CreateDbContext();

        var roleId = await db.ContributorRoles.Select(r => r.ContributorRoleId).FirstAsync(ct);
        var categoryId = await db.Categories.Select(c => c.CategoryId).FirstAsync(ct);
        var imageTypeId = await db.BookImageTypes.Select(t => t.BookImageTypeId).FirstAsync(ct);
        var borrowerStatusId = await db.BorrowerStatuses.Select(s => s.BorrowerStatusId).FirstAsync(ct);

        var publisher = new Publisher { Name = "Acme Press" };
        var person = new Person { DisplayName = "Ada Lovelace", SortName = "Lovelace, Ada" };
        db.Publishers.Add(publisher);
        db.People.Add(person);
        await db.SaveChangesAsync(ct);

        var book = new Book { Title = "A History of Computing", PublisherId = publisher.PublisherId, Added = BookAdded, Updated = BookAdded };
        ReaderwareBookFields.Fill(book);
        db.Books.Add(book);
        await db.SaveChangesAsync(ct);

        db.BookContributors.Add(new BookContributor { BookId = book.BookId, PersonId = person.PersonId, ContributorRoleId = roleId });
        VolumeAndChapterContents.Add(db, book.BookId, person.PersonId, roleId);
        db.BookCategories.Add(new BookCategory { BookId = book.BookId, CategoryId = categoryId });
        db.BookImages.Add(new BookImage { BookId = book.BookId, ImageData = CoverBytes, MimeType = "image/jpeg", BookImageTypeId = imageTypeId, IsPrimary = true, Added = BookAdded });

        var borrower = new Borrower { StatusId = borrowerStatusId, FirstName = "Grace" };
        db.Borrowers.Add(borrower);
        await db.SaveChangesAsync(ct);

        db.Loans.Add(new Loan { BookId = book.BookId, BorrowerId = borrower.BorrowerId, LoanedDate = BookAdded });
        db.Settings.Add(new Settings { Key = "FilterPanelWidth", Value = "210" });
        db.SavedSearches.Add(new SavedSearch { Name = "Sci-fi", QueryJson = "{}", CreatedAt = BookAdded });

        // Live presence — must NOT be copied.
        db.ClientSessions.Add(new ClientSession
        {
            SessionId = "abc", Hostname = "host", UserName = "user", AppVersion = "1.0", StartedAt = BookAdded, LastSeenAt = BookAdded,
        });

        await db.SaveChangesAsync(ct);
    }

    // Seeds many books, each with a distinct-byte cover image, so a migration crosses the non-image table batch
    // (CopyBatchSize, 100) and the image batch (ImageBatchSize, 50) several times.
    private async Task SeedManyBooksWithImagesAsync(int count)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = _source.CreateDbContext();
        var imageTypeId = await db.BookImageTypes.Select(t => t.BookImageTypeId).FirstAsync(ct);

        var books = new Book[count];
        for (var i = 0; i < count; i++)
            books[i] = new Book { Title = $"Book {i}", Added = BookAdded, Updated = BookAdded };
        db.Books.AddRange(books);
        await db.SaveChangesAsync(ct);

        for (var i = 0; i < count; i++)
            db.BookImages.Add(new BookImage
            {
                BookId = books[i].BookId,
                ImageData = [(byte)i, (byte)(i >> 8), 0x4E, 0x47, (byte)i], // distinct per image, to catch a swap
                MimeType = "image/png",
                BookImageTypeId = imageTypeId,
                IsPrimary = true,
                Added = BookAdded,
            });
        await db.SaveChangesAsync(ct);
    }

    private async Task<MigrationResult> MigrateAsync()
    {
        var service = new LibraryMigrationService();
        return await service.MigrateAsync(
            _source, _target, new SqliteIdentitySequenceResync(), progress: null, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Migrate_KeepsTextAsStored_AndTwoNamesThatDifferOnlyInComposition()
    {
        var ct = TestContext.Current.CancellationToken;
        await using (var db = _source.CreateDbContext())
        {
            var composed = new Publisher { Name = "Fr\u00E5n Bok" };
            var decomposed = new Publisher { Name = "placeholder" };
            db.Publishers.AddRange(composed, decomposed);
            await db.SaveChangesAsync(ct);
            await db.Publishers.Where(p => p.PublisherId == decomposed.PublisherId)
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.Name, "Fra\u030An Bok"), ct);
        }

        var result = await new LibraryMigrationService().MigrateAsync(_source, _target, new SqliteIdentitySequenceResync(), ct: ct);

        Assert.True(result.AllCountsMatch, $"failed at {result.FailedTable}: {result.ErrorMessage}");
        await using var moved = _target.CreateDbContext();
        var names = await moved.Publishers.Select(p => p.Name).ToListAsync(ct);
        Assert.Contains("Fr\u00E5n Bok", names);
        Assert.Contains("Fra\u030An Bok", names);
    }

    [Fact]
    public async Task Migrate_CopiesEveryTable_CountsMatch_AndAllCountsMatchIsTrue()
    {
        await SeedSourceAsync();

        var result = await MigrateAsync();

        Assert.True(result.Outcome == MigrationOutcome.Completed, $"failed at {result.FailedTable}: {result.ErrorMessage}");
        Assert.True(result.AllCountsMatch);
        Assert.All(result.Tables, t => Assert.Equal(t.SourceCount, t.TargetCount));

        await using var db = _target.CreateDbContext();
        Assert.Equal(1, await db.Books.CountAsync(TestContext.Current.CancellationToken));
        await ReaderwareBookFields.AssertCarriedAsync(db, await db.Books.SingleAsync(TestContext.Current.CancellationToken), TestContext.Current.CancellationToken);
        await VolumeAndChapterContents.AssertCarriedAsync(db, TestContext.Current.CancellationToken);
        Assert.Equal(1, await db.BookImages.CountAsync(TestContext.Current.CancellationToken));
        Assert.Equal(1, await db.Loans.CountAsync(TestContext.Current.CancellationToken));
        Assert.Equal(1, await db.BookContributors.CountAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Migrate_LargeCatalog_RoundTripsEveryRowAndImage_AcrossBatches()
    {
        const int count = 120; // > CopyBatchSize (100) for Book and > ImageBatchSize (50) for BookImage
        await SeedManyBooksWithImagesAsync(count);

        var result = await MigrateAsync();

        Assert.True(result.Outcome == MigrationOutcome.Completed, $"failed at {result.FailedTable}: {result.ErrorMessage}");
        Assert.True(result.AllCountsMatch);

        var ct = TestContext.Current.CancellationToken;
        await using var src = _source.CreateDbContext();
        await using var tgt = _target.CreateDbContext();
        Assert.Equal(count, await tgt.Books.CountAsync(ct));

        var sourceImages = await src.BookImages.AsNoTracking().ToDictionaryAsync(i => i.BookImageId, i => i.ImageData, ct);
        var targetImages = await tgt.BookImages.AsNoTracking().ToDictionaryAsync(i => i.BookImageId, i => i.ImageData, ct);
        // Every row and image copied across the batches, none dropped, duplicated, or swapped at a batch boundary.
        Assert.Equal(count, targetImages.Count);
        foreach (var (id, bytes) in sourceImages)
            Assert.Equal(bytes, targetImages[id]);
    }

    [Fact]
    public async Task Migrate_CoversEveryEntitySetInTheModel()
    {
        await SeedSourceAsync();

        var result = await MigrateAsync();

        Assert.True(result.Outcome == MigrationOutcome.Completed, $"failed at {result.FailedTable}: {result.ErrorMessage}");

        // Every DbSet on the context must appear in the per-table results, so a newly added table can
        // never be silently absent from the move. ClientSession is the one deliberate exception — it is
        // live process presence, not library data, and never travels.
        var expected = MigrationTableCoverage.TablesForEveryEntitySetExcept(nameof(BookDbContext.ClientSessions));
        Assert.NotEmpty(expected);

        var covered = result.Tables.Select(t => t.Table).ToHashSet();
        var missing = expected.Where(t => !covered.Contains(t)).ToList();
        Assert.True(missing.Count == 0,
            $"Move result is missing per-table entries for: {string.Join(", ", missing)}");
    }

    [Fact]
    public async Task Migrate_ExcludesClientSession()
    {
        await SeedSourceAsync();
        await using (var srcDb = _source.CreateDbContext())
            Assert.Equal(1, await srcDb.ClientSessions.CountAsync(TestContext.Current.CancellationToken));

        await MigrateAsync();

        await using var db = _target.CreateDbContext();
        Assert.Equal(0, await db.ClientSessions.CountAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Migrate_PreservesPrimaryKeys_ImageBytes_AndUtcDates()
    {
        await SeedSourceAsync();

        await MigrateAsync();

        await using var db = _target.CreateDbContext();
        var book = await db.Books.SingleAsync(TestContext.Current.CancellationToken);
        Assert.Equal(1, book.BookId);
        Assert.Equal(BookAdded, book.Added);

        var image = await db.BookImages.SingleAsync(TestContext.Current.CancellationToken);
        Assert.Equal(CoverBytes, image.ImageData);
    }

    [Fact]
    public async Task Migrate_TargetRemainsUsable_NewInsertGetsFreshId()
    {
        await SeedSourceAsync();

        await MigrateAsync();

        await using var db = _target.CreateDbContext();
        var added = new Book { Title = "Brand New" };
        db.Books.Add(added);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        Assert.True(added.BookId > 1, $"expected a fresh id past the copied max, got {added.BookId}");
    }

    [Fact]
    public async Task Migrate_OverwritesExistingTargetData()
    {
        await SeedSourceAsync();

        // Pre-existing junk in the target must be cleared so counts verify against the source.
        await using (var pre = _target.CreateDbContext())
        {
            pre.Publishers.Add(new Publisher { Name = "Stale" });
            await pre.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        var result = await MigrateAsync();

        Assert.True(result.AllCountsMatch, "counts should match once the target is cleared and recopied");
        await using var db = _target.CreateDbContext();
        Assert.False(await db.Publishers.AnyAsync(p => p.Name == "Stale", TestContext.Current.CancellationToken));
    }
}
