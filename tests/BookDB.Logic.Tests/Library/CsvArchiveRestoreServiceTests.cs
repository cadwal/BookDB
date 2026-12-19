using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using BookDB.Data;
using BookDB.Data.DbContexts;
using BookDB.Data.Sqlite;
using BookDB.Logic.Library;
using BookDB.Logic.Lookups;
using BookDB.Models.Configuration;
using BookDB.Models.Results;
using BookDB.Models.Entities;
using DbUp;
using Microsoft.EntityFrameworkCore;
using Xunit;
using BookDB.TestSupport;

namespace BookDB.Logic.Tests.Library;

/// <summary>
/// Exercises the CSV-archive restore engine SQLite→SQLite end to end: a real archive produced by the backup
/// service is restored into a separate database, proving the scalar-only CSV round-trip, FK-safe import,
/// transactional rollback on failure, and that ClientSession is never restored.
/// </summary>
public sealed class CsvArchiveRestoreServiceTests : IDisposable
{
    private readonly string _sourcePath = TempDbPath();
    private readonly string _targetPath = TempDbPath();
    private readonly string _workDir = Path.Combine(TestTemp.Root, $"bookdb_restore_work_{Guid.NewGuid():N}");

    public CsvArchiveRestoreServiceTests() => Directory.CreateDirectory(_workDir);

    public void Dispose()
    {
        SqliteTestDatabase.Delete(_sourcePath);
        SqliteTestDatabase.Delete(_targetPath);
        try { Directory.Delete(_workDir, recursive: true); } catch { /* best effort */ }
    }

    private static string TempDbPath() => Path.Combine(TestTemp.Root, $"bookdb_restore_{Guid.NewGuid():N}.db");

    private static TestBookDbContextFactory BuildFactory(string path)
    {
        var cs = $"Data Source={path}";
        var upgrader = SqliteExtensions.SqliteDatabase(DeployChanges.To, cs)
            .WithScriptsEmbeddedInAssembly(Assembly.GetAssembly(typeof(SqliteDbUpRunner))!, n => n.Contains(".Migrations."))
            .LogToNowhere().Build();
        var result = upgrader.PerformUpgrade();
        if (!result.Successful)
            throw new InvalidOperationException($"DbUp migration failed: {result.Error}");
        var options = new DbContextOptionsBuilder<BookDbContext>().UseBookDbSqlite(cs).Options;
        return new TestBookDbContextFactory(options);
    }

    private BackupService BackupServiceFor(TestBookDbContextFactory factory, string dbPath)
    {
        var settings = new AppSettings { SqliteLibraryPath = dbPath };
        return new BackupService(factory, settings, new LookupService(factory),
            new DataChangeTracker(), new SqliteBackupStrategy(factory, settings));
    }

    private static readonly byte[] CoverBytes = [0x89, 0x50, 0x4E, 0x47, 0xAB, 0xCD];
    private static readonly DateTime BookAdded = new(2026, 2, 3, 4, 5, 6, DateTimeKind.Utc);

    private static async Task SeedAsync(TestBookDbContextFactory factory)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = factory.CreateDbContext();
        var roleId = await db.ContributorRoles.Select(r => r.ContributorRoleId).FirstAsync(ct);
        var categoryId = await db.Categories.Select(c => c.CategoryId).FirstAsync(ct);
        var imageTypeId = await db.BookImageTypes.Select(t => t.BookImageTypeId).FirstAsync(ct);
        var statusId = await db.BorrowerStatuses.Select(s => s.BorrowerStatusId).FirstAsync(ct);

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
        db.BookImages.Add(new BookImage { BookId = book.BookId, ImageData = CoverBytes, MimeType = "image/png", BookImageTypeId = imageTypeId, IsPrimary = true, Added = BookAdded });
        var borrower = new Borrower { StatusId = statusId, FirstName = "Grace" };
        db.Borrowers.Add(borrower);
        await db.SaveChangesAsync(ct);

        db.Loans.Add(new Loan { BookId = book.BookId, BorrowerId = borrower.BorrowerId, LoanedDate = BookAdded });
        db.ClientSessions.Add(new ClientSession { SessionId = "s1", Hostname = "h", UserName = "u", AppVersion = "1", StartedAt = BookAdded, LastSeenAt = BookAdded });
        await db.SaveChangesAsync(ct);
    }

    // Seeds one book with many distinct-byte cover images, so a backup/restore round-trip crosses several of the
    // engines' 50-image batches.
    private static async Task SeedManyImagesAsync(TestBookDbContextFactory factory, int imageCount)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = factory.CreateDbContext();
        var imageTypeId = await db.BookImageTypes.Select(t => t.BookImageTypeId).FirstAsync(ct);

        var book = new Book { Title = "Gallery", Added = BookAdded, Updated = BookAdded };
        db.Books.Add(book);
        await db.SaveChangesAsync(ct);

        for (var i = 0; i < imageCount; i++)
            db.BookImages.Add(new BookImage
            {
                BookId = book.BookId,
                ImageData = [(byte)i, (byte)(i >> 8), 0x4E, 0x47, (byte)i], // distinct per image, to catch a swap
                MimeType = "image/png",
                BookImageTypeId = imageTypeId,
                IsPrimary = i == 0,
                DisplayOrder = i,
                Added = BookAdded,
            });
        await db.SaveChangesAsync(ct);
    }

    private async Task<string> BuildArchiveAsync()
    {
        var source = BuildFactory(_sourcePath);
        await SeedAsync(source);
        return await BackupServiceFor(source, _sourcePath)
            .BackupCsvArchiveAsync(_workDir, TestContext.Current.CancellationToken, explicitFileName: "archive.zip");
    }

    private CsvArchiveRestoreService RestoreServiceFor(TestBookDbContextFactory target)
        => new(target, new SqliteIdentitySequenceResync(), BackupServiceFor(target, _targetPath));

    [Fact]
    public async Task Restore_RoundTrips_CatalogData_AndExcludesClientSession()
    {
        var ct = TestContext.Current.CancellationToken;
        var archive = await BuildArchiveAsync();
        var target = BuildFactory(_targetPath);

        var result = await RestoreServiceFor(target).RestoreAsync(archive, _workDir, progress: null, ct: ct);

        Assert.True(result.Data.Outcome == MigrationOutcome.Completed, $"failed at {result.Data.FailedTable}: {result.Data.ErrorMessage}");
        Assert.True(result.Data.AllCountsMatch);

        await using var db = target.CreateDbContext();
        var book = await db.Books.SingleAsync(ct);
        Assert.Equal("A History of Computing", book.Title);
        Assert.Equal(BookAdded, book.Added);
        await ReaderwareBookFields.AssertCarriedAsync(db, book, ct);
        await VolumeAndChapterContents.AssertCarriedAsync(db, ct);
        Assert.Equal(1, await db.Loans.CountAsync(ct));
        Assert.Equal(1, await db.BookContributors.CountAsync(ct));
        var image = await db.BookImages.SingleAsync(ct);
        Assert.Equal(CoverBytes, image.ImageData);
        Assert.Equal(0, await db.ClientSessions.CountAsync(ct)); // never in the archive
    }

    [Fact]
    public async Task Restore_CoversEveryEntitySetInTheModel()
    {
        var ct = TestContext.Current.CancellationToken;
        var archive = await BuildArchiveAsync();
        var target = BuildFactory(_targetPath);

        var result = await RestoreServiceFor(target).RestoreAsync(archive, _workDir, progress: null, ct: ct);

        Assert.True(result.Data.Outcome == MigrationOutcome.Completed, $"failed at {result.Data.FailedTable}: {result.Data.ErrorMessage}");

        // Every DbSet on the context must appear in the per-table restore results, so a newly added table
        // can never be silently absent from the restore. Deliberate exceptions: ClientSession never travels;
        // Settings is upserted outside the verified-count results; BorrowerStatus and BookImageType are
        // fixed schema-seeded enums the restore leaves as the target's own DDL seeds.
        var expected = MigrationTableCoverage.TablesForEveryEntitySetExcept(
            nameof(BookDbContext.ClientSessions), nameof(BookDbContext.Settings),
            nameof(BookDbContext.BorrowerStatuses), nameof(BookDbContext.BookImageTypes));
        Assert.NotEmpty(expected);

        var covered = result.Data.Tables.Select(t => t.Table).ToHashSet();
        var missing = expected.Where(t => !covered.Contains(t)).ToList();
        Assert.True(missing.Count == 0,
            $"Restore result is missing per-table entries for: {string.Join(", ", missing)}");
    }

    [Fact]
    public async Task Restore_RoundTrips_AllImages_AcrossMultipleBatches()
    {
        var ct = TestContext.Current.CancellationToken;
        const int imageCount = 120; // > the 50-image batch size, so export and import both loop several times

        var source = BuildFactory(_sourcePath);
        await SeedManyImagesAsync(source, imageCount);
        var archive = await BackupServiceFor(source, _sourcePath)
            .BackupCsvArchiveAsync(_workDir, ct, explicitFileName: "images.zip");

        var target = BuildFactory(_targetPath);
        var result = await RestoreServiceFor(target).RestoreAsync(archive, _workDir, progress: null, ct: ct);
        Assert.True(result.Data.Outcome == MigrationOutcome.Completed, $"failed at {result.Data.FailedTable}: {result.Data.ErrorMessage}");

        await using var src = source.CreateDbContext();
        await using var tgt = target.CreateDbContext();
        var sourceImages = await src.BookImages.AsNoTracking().ToDictionaryAsync(i => i.BookImageId, i => i.ImageData, ct);
        var targetImages = await tgt.BookImages.AsNoTracking().ToDictionaryAsync(i => i.BookImageId, i => i.ImageData, ct);

        // Every cover round-trips with its exact bytes and key — none dropped, duplicated, or swapped at a batch boundary.
        Assert.Equal(imageCount, targetImages.Count);
        Assert.Equal(sourceImages.Count, targetImages.Count);
        foreach (var (id, bytes) in sourceImages)
            Assert.Equal(bytes, targetImages[id]);
    }

    [Fact]
    public async Task Restore_TargetRemainsUsable_NewInsertGetsFreshId()
    {
        var ct = TestContext.Current.CancellationToken;
        var archive = await BuildArchiveAsync();
        var target = BuildFactory(_targetPath);
        await RestoreServiceFor(target).RestoreAsync(archive, _workDir, progress: null, ct: ct);

        await using var db = target.CreateDbContext();
        var fresh = new Book { Title = "New" };
        db.Books.Add(fresh);
        await db.SaveChangesAsync(ct);
        Assert.True(fresh.BookId > 1);
    }

    [Fact]
    public async Task Restore_AppliesPreferenceSettings_ButKeepsMachineSpecificLiveValues()
    {
        var ct = TestContext.Current.CancellationToken;
        var source = BuildFactory(_sourcePath);
        await SeedAsync(source);
        await using (var db = source.CreateDbContext())
        {
            db.Settings.Add(new Settings { Key = "DefaultCollectionId", Value = "7" }); // a user preference
            db.Settings.Add(new Settings { Key = "Library.DefaultCurrency", Value = "AUD" }); // the library's own
            db.Settings.Add(new Settings { Key = "WindowWidth", Value = "999" });        // machine-specific
            await db.SaveChangesAsync(ct);
        }
        var archive = await BackupServiceFor(source, _sourcePath)
            .BackupCsvArchiveAsync(_workDir, ct, explicitFileName: "settings.zip");

        var target = BuildFactory(_targetPath);
        await using (var db = target.CreateDbContext())
        {
            db.Settings.Add(new Settings { Key = "WindowWidth", Value = "111" }); // this machine's live layout
            await db.SaveChangesAsync(ct);
        }

        await RestoreServiceFor(target).RestoreAsync(archive, _workDir, progress: null, ct: ct);

        await using var check = target.CreateDbContext();
        Assert.Equal("7", (await check.Settings.SingleAsync(s => s.Key == "DefaultCollectionId", ct)).Value);
        Assert.Equal("AUD", (await check.Settings.SingleOrDefaultAsync(s => s.Key == "Library.DefaultCurrency", ct))?.Value);
        Assert.Equal("111", (await check.Settings.SingleAsync(s => s.Key == "WindowWidth", ct)).Value);
    }

    [Fact]
    public async Task Restore_TakesItsSafetyBackupWithoutRecordingIt()
    {
        var ct = TestContext.Current.CancellationToken;
        var archive = await BuildArchiveAsync(); // its settings were read before the backup recorded itself
        var target = BuildFactory(_targetPath);

        await RestoreServiceFor(target).RestoreAsync(archive, _workDir, progress: null, ct: ct);

        Assert.Null(await new LookupService(target).GetAsync("AutoBackup.LastRun", ct));
    }

    [Fact]
    public async Task Restore_IntoExplicitTarget_LandsThere_AndLeavesActiveBackendUntouched()
    {
        var ct = TestContext.Current.CancellationToken;
        var archive = await BuildArchiveAsync(); // _sourcePath now holds a 1-book catalog

        // The "active" backend is the source; give it an extra book that is NOT in the archive.
        var active = BuildFactory(_sourcePath);
        await using (var db = active.CreateDbContext())
        {
            db.Books.Add(new Book { Title = "Active-only" });
            await db.SaveChangesAsync(ct);
        }
        var engine = new CsvArchiveRestoreService(active, new SqliteIdentitySequenceResync(), BackupServiceFor(active, _sourcePath));

        var targetB = BuildFactory(_targetPath);
        var target = new RestoreTargetServices(targetB, new SqliteIdentitySequenceResync(), BackupServiceFor(targetB, _targetPath));

        var result = await engine.RestoreAsync(archive, _workDir, progress: null, target: target, ct: ct);

        Assert.True(result.Data.Outcome == MigrationOutcome.Completed, $"failed at {result.Data.FailedTable}: {result.Data.ErrorMessage}");

        await using (var b = targetB.CreateDbContext())
            Assert.Equal(1, await b.Books.CountAsync(ct)); // the archive landed in the explicit target
        await using (var a = active.CreateDbContext())
            Assert.Equal(2, await a.Books.CountAsync(ct)); // the active backend was never cleared
    }

    [Fact]
    public async Task Restore_MidFailure_RollsBack_AndKeepsOriginalData()
    {
        var ct = TestContext.Current.CancellationToken;
        var archive = await BuildArchiveAsync();

        // Corrupt the archive so a Loan references a borrower that won't exist (Borrowers emptied) — the FK-enforced
        // Loan import must fail and roll the whole restore back.
        var corrupted = CorruptArchiveRemovingBorrowers(archive);

        var target = BuildFactory(_targetPath);
        await using (var seed = target.CreateDbContext())
        {
            seed.Books.Add(new Book { Title = "Original" });
            await seed.SaveChangesAsync(ct);
        }

        var result = await RestoreServiceFor(target).RestoreAsync(corrupted, _workDir, progress: null, ct: ct);

        Assert.Equal(MigrationOutcome.Failed, result.Data.Outcome);
        Assert.Equal(MigrationTable.Loan, result.Data.FailedTable);

        await using var db = target.CreateDbContext();
        var book = await db.Books.SingleAsync(ct); // the clear + partial import was rolled back
        Assert.Equal("Original", book.Title);
    }

    [Fact]
    public async Task AnArchiveWithSeveralPrimariesForABook_RestoresWithOne_TheFrontCoverWithTheLowestOrder()
    {
        var ct = TestContext.Current.CancellationToken;
        var source = BuildFactory(_sourcePath);
        await SeedManyImagesAsync(source, 3);
        var archive = await BackupServiceFor(source, _sourcePath).BackupCsvArchiveAsync(_workDir, ct, explicitFileName: "primaries.zip");
        var doctored = ArchiveFromBefore42WithEveryImagePrimary(archive);
        var target = BuildFactory(_targetPath);

        var result = await RestoreServiceFor(target).RestoreAsync(doctored, _workDir, progress: null, ct: ct);

        Assert.True(result.Data.Outcome == MigrationOutcome.Completed, $"failed at {result.Data.FailedTable}: {result.Data.ErrorMessage}");
        await using var db = target.CreateDbContext();
        Assert.Equal(3, await db.BookImages.CountAsync(ct));
        var primary = await db.BookImages.SingleAsync(image => image.IsPrimary, ct);
        Assert.Equal(1, primary.DisplayOrder);
        Assert.Equal(BookImageTypeId.FrontCover, primary.BookImageTypeId);
    }

    [Fact]
    public async Task AnArchiveFromBefore42_WithoutTheReaderwareBookFields_Restores_WithThoseFieldsEmpty()
    {
        var ct = TestContext.Current.CancellationToken;
        var archive = ArchiveFromBefore42WithoutReaderwareBookFields(await BuildArchiveAsync());
        var target = BuildFactory(_targetPath);

        var result = await RestoreServiceFor(target).RestoreAsync(archive, _workDir, progress: null, ct: ct);

        Assert.True(result.Data.Outcome == MigrationOutcome.Completed, $"failed at {result.Data.FailedTable}: {result.Data.ErrorMessage}");
        await using var db = target.CreateDbContext();
        var book = await db.Books.SingleAsync(ct);
        Assert.Equal("A History of Computing", book.Title);
        Assert.Null(book.Barcode);
        Assert.Null(book.UserNumber);
        Assert.Null(book.CoverConditionId);
        Assert.Null(book.SalePrice);
        Assert.Null(book.SalePriceCurrency);
        Assert.Null(book.SaleDate);
        Assert.False(book.BuyerWaiting);
        Assert.Null(book.WeightUnit);
    }

    private string ArchiveFromBefore42WithoutReaderwareBookFields(string archive)
    {
        string[] added =
        [
            nameof(Book.Barcode), nameof(Book.UserNumber), nameof(Book.CoverConditionId), nameof(Book.SalePrice),
            nameof(Book.SalePriceCurrency), nameof(Book.SaleDate), nameof(Book.BuyerWaiting),
            nameof(Book.WeightUnit),
        ];
        var extract = Path.Combine(_workDir, "before-4.2");
        ZipFile.ExtractToDirectory(archive, extract);
        RemoveColumns(Path.Combine(extract, "Books.csv"), added);
        var doctored = Path.Combine(_workDir, "before-4.2.zip");
        ZipFile.CreateFromDirectory(extract, doctored);
        return doctored;
    }

    [Fact]
    public async Task AnArchiveFromBefore42_WithoutVolumeAndChapterContents_Restores_TheirNumbers_WithTheNewFieldsEmpty()
    {
        var ct = TestContext.Current.CancellationToken;
        var archive = ArchiveFromBefore42WithoutVolumeAndChapterContents(await BuildArchiveAsync());
        var target = BuildFactory(_targetPath);

        var result = await RestoreServiceFor(target).RestoreAsync(archive, _workDir, progress: null, ct: ct);

        Assert.True(result.Data.Outcome == MigrationOutcome.Completed, $"failed at {result.Data.FailedTable}: {result.Data.ErrorMessage}");
        await using var db = target.CreateDbContext();
        var volume = await db.BookVolumes.SingleAsync(ct);
        Assert.Equal(1, volume.VolumeNumber);
        Assert.Null(volume.Title);
        var chapter = await db.BookChapters.SingleAsync(ct);
        Assert.Equal(2, chapter.ChapterNumber);
        Assert.Null(chapter.Title);
        Assert.Null(chapter.RatingId);
        Assert.False(chapter.Favorite);
        Assert.Equal(0, chapter.ReadCount);
        Assert.Null(chapter.Comments);
        Assert.Null(chapter.MediaLink);
        Assert.Equal(0, await db.BookChapterContributors.CountAsync(ct));
    }

    private string ArchiveFromBefore42WithoutVolumeAndChapterContents(string archive)
    {
        var extract = Path.Combine(_workDir, "contents-before-4.2");
        ZipFile.ExtractToDirectory(archive, extract);
        RemoveColumns(Path.Combine(extract, "BookVolumes.csv"), [nameof(BookVolume.Title)]);
        RemoveColumns(Path.Combine(extract, "BookChapters.csv"),
        [
            nameof(BookChapter.Title), nameof(BookChapter.RatingId), nameof(BookChapter.Favorite),
            nameof(BookChapter.ReadCount), nameof(BookChapter.Comments), nameof(BookChapter.MediaLink),
        ]);
        File.Delete(Path.Combine(extract, "BookChapterContributors.csv"));
        var doctored = Path.Combine(_workDir, "contents-before-4.2.zip");
        ZipFile.CreateFromDirectory(extract, doctored);
        return doctored;
    }

    [Fact]
    public async Task AnArchiveFromBefore42_WithCategoryCollections_Restores_EveryCategoryAndBookCategory()
    {
        var ct = TestContext.Current.CancellationToken;
        var archive = ArchiveFromBefore42WithCategoryCollections(await BuildArchiveAsync());
        var target = BuildFactory(_targetPath);

        var result = await RestoreServiceFor(target).RestoreAsync(archive, _workDir, progress: null, ct: ct);

        Assert.True(result.Data.Outcome == MigrationOutcome.Completed, $"failed at {result.Data.FailedTable}: {result.Data.ErrorMessage}");
        Assert.True(result.Data.AllCountsMatch);
        await using var source = BuildFactory(_sourcePath).CreateDbContext();
        await using var db = target.CreateDbContext();
        Assert.Equal(
            await source.Categories.OrderBy(c => c.CategoryId).Select(c => c.Name).ToListAsync(ct),
            await db.Categories.OrderBy(c => c.CategoryId).Select(c => c.Name).ToListAsync(ct));
        var bookCategory = await db.BookCategories.SingleAsync(ct);
        Assert.Equal(await source.BookCategories.Select(bc => bc.CategoryId).SingleAsync(ct), bookCategory.CategoryId);
    }

    // Before 4.2 every archive carried the CategoryCollection seed: each category paired with each collection.
    private string ArchiveFromBefore42WithCategoryCollections(string archive)
    {
        var extract = Path.Combine(_workDir, "category-collections");
        ZipFile.ExtractToDirectory(archive, extract);
        Assert.False(File.Exists(Path.Combine(extract, "CategoryCollections.csv")));
        File.WriteAllLines(Path.Combine(extract, "CategoryCollections.csv"),
            ["CategoryId,CollectionId", "1,1", "2,1", "1,2"]);
        var doctored = Path.Combine(_workDir, "category-collections-before-4.2.zip");
        ZipFile.CreateFromDirectory(extract, doctored);
        return doctored;
    }

    // The seeded values hold no comma, so a plain split is enough here.
    private static void RemoveColumns(string csvPath, string[] columns)
    {
        var lines = File.ReadAllLines(csvPath);
        var header = lines[0].Split(',');
        var kept = Enumerable.Range(0, header.Length).Where(i => !columns.Contains(header[i])).ToArray();
        Assert.Equal(header.Length - columns.Length, kept.Length);
        for (var i = 0; i < lines.Length; i++)
        {
            var cells = lines[i].Split(',');
            lines[i] = string.Join(',', kept.Select(column => cells[column]));
        }
        File.WriteAllLines(csvPath, lines);
    }

    // Before 4.2 the schema allowed several primaries per book: every image is marked primary here, and the first is
    // made a back cover, so the front cover with the lowest order is the second image.
    private string ArchiveFromBefore42WithEveryImagePrimary(string archive)
    {
        var extract = Path.Combine(_workDir, "primaries");
        ZipFile.ExtractToDirectory(archive, extract);
        var imagesCsv = Path.Combine(extract, "BookImages.csv");
        var lines = File.ReadAllLines(imagesCsv);
        var header = lines[0].Split(',');
        var primaryColumn = Array.IndexOf(header, nameof(BookImage.IsPrimary));
        var typeColumn = Array.IndexOf(header, nameof(BookImage.BookImageTypeId));
        var trueToken = lines.Skip(1).Select(line => line.Split(',')[primaryColumn]).First(value => !string.Equals(value, "False", StringComparison.OrdinalIgnoreCase) && value != "0");
        for (var i = 1; i < lines.Length; i++)
        {
            var cells = lines[i].Split(',');
            cells[primaryColumn] = trueToken;
            if (i == 1)
                cells[typeColumn] = BookImageTypeId.BackCover.ToString(System.Globalization.CultureInfo.InvariantCulture);
            lines[i] = string.Join(',', cells);
        }
        File.WriteAllLines(imagesCsv, lines);
        var doctored = Path.Combine(_workDir, "primaries-before-4.2.zip");
        ZipFile.CreateFromDirectory(extract, doctored);
        return doctored;
    }

    private string CorruptArchiveRemovingBorrowers(string archive)
    {
        var extract = Path.Combine(_workDir, "corrupt");
        ZipFile.ExtractToDirectory(archive, extract);
        // Keep the header row only, so no Borrower rows are imported.
        var borrowersCsv = Path.Combine(extract, "Borrowers.csv");
        var header = File.ReadLines(borrowersCsv).First();
        File.WriteAllText(borrowersCsv, header + Environment.NewLine);
        var corrupted = Path.Combine(_workDir, "corrupted.zip");
        ZipFile.CreateFromDirectory(extract, corrupted);
        return corrupted;
    }
}
