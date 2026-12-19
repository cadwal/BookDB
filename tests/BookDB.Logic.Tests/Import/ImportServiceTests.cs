using BookDB.Data.Sqlite;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using BookDB.Data.DbContexts;
using BookDB.Logic.Import;
using BookDB.Logic.Lookups;
using BookDB.Models.Entities;
using DbUp;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using BookDB.TestSupport;

namespace BookDB.Logic.Tests.Import;

/// <summary>
/// ImportService integration tests using temp-file SQLite (not in-memory — FTS5 requires it).
/// Uses a MockBackupParser to return synthetic ParsedBackup without reading real files.
/// </summary>
public sealed class ImportServiceTests : IDisposable
{
    private readonly string _dbPath;
    private readonly TestBookDbContextFactory _factory;

    public ImportServiceTests()
    {
        _dbPath = Path.Combine(TestTemp.Root, $"bookdb_import_test_{Guid.NewGuid():N}.db");

        var connectionString = $"Data Source={_dbPath}";

        var upgrader = SqliteExtensions.SqliteDatabase(DeployChanges.To, connectionString)
            .WithScriptsEmbeddedInAssembly(
                Assembly.GetAssembly(typeof(BookDB.Data.Sqlite.SqliteDbUpRunner))!,
                name => name.Contains(".Migrations."))
            .LogToNowhere()
            .Build();

        var result = upgrader.PerformUpgrade();
        if (!result.Successful)
            throw new InvalidOperationException($"DbUp migration failed: {result.Error}");

        var options = new DbContextOptionsBuilder<BookDbContext>()
            .UseBookDbSqlite(connectionString)
            .UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking)
            .Options;

        _factory = new TestBookDbContextFactory(options);
    }

    public void Dispose()
    {
        SqliteTestDatabase.Delete(_dbPath);
    }

    private ImportService CreateImportService(ParsedBackup backup, string overwritePolicy = "Skip")
    {
        var mockParser = new MockBackupParser(backup);
        var stubSettings = new StubSettingsService(overwritePolicy);
        return new ImportService(_factory, mockParser, stubSettings, NullLogger<ImportService>.Instance);
    }

    /// <summary>Stub ISettingsService that returns a fixed OverwritePolicy value.</summary>
    private sealed class StubSettingsService : ISettingsService
    {
        private readonly string _overwritePolicy;
        public StubSettingsService(string overwritePolicy) => _overwritePolicy = overwritePolicy;
        public Task<string?> GetAsync(string key, CancellationToken ct = default) =>
            Task.FromResult<string?>(key == "Import.OverwritePolicy" ? _overwritePolicy : null);
        public Task SetAsync(string key, string? value, CancellationToken ct = default) =>
            Task.CompletedTask;
    }

    private static ParsedBook MakeParsedBook(int rowKey, string title, string? isbn = null)
        => new()
        {
            RowKey = rowKey,
            Title = title,
            Isbn = isbn,
        };

    [Fact]
    public async Task PreviewReturnsCorrectCount()
    {
        var backup = new ParsedBackup
        {
            Books =
            [
                MakeParsedBook(1, "Book 1", "978-1"),
                MakeParsedBook(2, "Book 2", "978-2"),
                MakeParsedBook(3, "Book 3", "978-3"),
                MakeParsedBook(4, "Book 4", "978-4"),
                MakeParsedBook(5, "Book 5", "978-5"),
            ]
        };

        var svc = CreateImportService(backup);
        var preview = await svc.PreviewAsync("mock-path", collectionId: 1, TestContext.Current.CancellationToken);

        Assert.Equal(5, preview.TotalRecords);
        Assert.Equal(5, preview.RecordsWithIsbn);
        Assert.Equal(0, preview.RecordsWithoutIsbn);
        Assert.Equal(5, preview.SampleRows.Count); // first 10, but only 5 exist
    }

    [Fact]
    public async Task ImportCreatesNewBooks()
    {
        var backup = new ParsedBackup
        {
            Books =
            [
                MakeParsedBook(1, "Alpha", "978-A"),
                MakeParsedBook(2, "Beta",  "978-B"),
                MakeParsedBook(3, "Gamma", "978-C"),
            ]
        };

        var svc = CreateImportService(backup);
        var result = await svc.ImportAsync("mock-path", collectionId: 1, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(3, result.Imported);
        Assert.Equal(0, result.Updated);
        Assert.Equal(0, result.Skipped);
        Assert.False(result.WasCancelled);
    }

    [Fact]
    public async Task ImportSkipsFullDuplicates()
    {
        // Pre-seed existing book with all fields populated
        await using var db = await _factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        db.Books.Add(new Book
        {
            CollectionId = 1,
            Title = "Existing",
            Isbn = "978-DUP",
            Subtitle = "Already has subtitle",
            Keywords = "existing keywords",
            Added = DateTime.UtcNow,
            Updated = DateTime.UtcNow
        });
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var backup = new ParsedBackup
        {
            Books =
            [
                new ParsedBook { RowKey = 1, Title = "Duplicate", Isbn = "978-DUP" }
            ]
        };

        var svc = CreateImportService(backup);
        var result = await svc.ImportAsync("mock-path", collectionId: 1, cancellationToken: TestContext.Current.CancellationToken);

        // Should be skipped — existing book has no empty fields to fill from this imported record
        Assert.Equal(0, result.Imported);
        Assert.Equal(1, result.Skipped);
        Assert.Equal(0, result.Updated);
    }

    [Fact]
    public async Task ImportAsync_KeepsAWeightsUnit()
    {
        var backup = new ParsedBackup
        {
            Books = [new ParsedBook { RowKey = 1, Title = "Heavy", Isbn = "978-WEIGHT", Weight = 2.8m, WeightUnit = "lb" }]
        };

        var result = await CreateImportService(backup).ImportAsync("mock-path", collectionId: 1, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(1, result.Imported);
        await using var verifyDb = await _factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        var imported = await verifyDb.Books.SingleAsync(b => b.Isbn == "978-WEIGHT", TestContext.Current.CancellationToken);
        Assert.Equal(2.8m, imported.Weight);
        Assert.Equal("lb", imported.WeightUnit);
    }

    [Fact]
    public async Task AnOverwrite_ReplacesAWeightWithItsUnit_EvenNone()
    {
        await using (var db = await _factory.CreateDbContextAsync(TestContext.Current.CancellationToken))
        {
            db.Books.Add(new Book
            {
                Title = "Existing", Isbn = "978-REWEIGH", Weight = 7.8m, WeightUnit = "oz",
                Added = DateTime.UtcNow, Updated = DateTime.UtcNow,
            });
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }
        var backup = new ParsedBackup
        {
            Books = [new ParsedBook { RowKey = 1, Title = "Existing", Isbn = "978-REWEIGH", Weight = 220m }]
        };

        var result = await CreateImportService(backup, overwritePolicy: "Overwrite")
            .ImportAsync("mock-path", collectionId: 1, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(1, result.Updated);
        await using var verifyDb = await _factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        var updated = await verifyDb.Books.SingleAsync(b => b.Isbn == "978-REWEIGH", TestContext.Current.CancellationToken);
        Assert.Equal(220m, updated.Weight);
        Assert.Null(updated.WeightUnit);
    }

    [Fact]
    public async Task AnOverwrite_ReplacesTheCopiesReadCountAndFlags()
    {
        await using (var db = await _factory.CreateDbContextAsync(TestContext.Current.CancellationToken))
        {
            db.Books.Add(new Book
            {
                Title = "Existing", Isbn = "978-RECOUNT", Copies = 3, ReadCount = 4, Favorite = true, OutOfPrint = false,
                Added = DateTime.UtcNow, Updated = DateTime.UtcNow,
            });
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }
        var backup = new ParsedBackup
        {
            Books = [new ParsedBook { RowKey = 1, Title = "Existing", Isbn = "978-RECOUNT", Copies = 1, ReadCount = 6, Favorite = false, OutOfPrint = true }]
        };

        var result = await CreateImportService(backup, overwritePolicy: "Overwrite")
            .ImportAsync("mock-path", collectionId: 1, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(1, result.Updated);
        await using var verifyDb = await _factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        var updated = await verifyDb.Books.SingleAsync(b => b.Isbn == "978-RECOUNT", TestContext.Current.CancellationToken);
        Assert.Equal(1, updated.Copies);
        Assert.Equal(6, updated.ReadCount);
        Assert.False(updated.Favorite);
        Assert.True(updated.OutOfPrint);
    }

    [Fact]
    public async Task AnOverwrite_OfTheSameTextDecomposed_ChangesNothing()
    {
        var stamped = new DateTime(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc);
        await using (var db = await _factory.CreateDbContextAsync(TestContext.Current.CancellationToken))
        {
            db.Books.Add(new Book
            {
                Title = "Existing", Isbn = "978-COMPOSED", Comments = "Caf\u00e9", Copies = 1, CollectionId = 1,
                Added = stamped, Updated = stamped,
            });
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }
        var backup = new ParsedBackup
        {
            Books = [new ParsedBook { RowKey = 1, Title = "Existing", Isbn = "978-COMPOSED", Comments = "Cafe\u0301", Copies = 1 }]
        };

        var result = await CreateImportService(backup, overwritePolicy: "Overwrite")
            .ImportAsync("mock-path", collectionId: 1, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(0, result.Updated);
        await using var verifyDb = await _factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        var kept = await verifyDb.Books.SingleAsync(b => b.Isbn == "978-COMPOSED", TestContext.Current.CancellationToken);
        Assert.Equal(stamped, kept.Updated);
    }

    [Fact]
    public async Task ImportUpdatesEmptyFields()
    {
        // Pre-seed existing book with empty Subtitle
        await using var db = await _factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        db.Books.Add(new Book
        {
            Title = "Existing",
            Isbn = "978-FILL",
            Subtitle = null,
            Added = DateTime.UtcNow,
            Updated = DateTime.UtcNow
        });
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var backup = new ParsedBackup
        {
            Books =
            [
                new ParsedBook { RowKey = 1, Title = "Update Source", Isbn = "978-FILL", Subtitle = "New Subtitle" }
            ]
        };

        var svc = CreateImportService(backup);
        var result = await svc.ImportAsync("mock-path", collectionId: 1, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(1, result.Updated);
        Assert.Equal(0, result.Imported);

        // Verify the subtitle was filled in
        await using var verifyDb = await _factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        var updated = await verifyDb.Books.FirstAsync(b => b.Isbn == "978-FILL", TestContext.Current.CancellationToken);
        Assert.Equal("New Subtitle", updated.Subtitle);
    }

    [Fact]
    public async Task ImportFlagsNullIsbnBooks()
    {
        var backup = new ParsedBackup
        {
            Books =
            [
                new ParsedBook { RowKey = 1, Title = "No ISBN Book", Isbn = null },
                new ParsedBook { RowKey = 2, Title = "Has ISBN Book", Isbn = "978-OK" },
            ]
        };

        var svc = CreateImportService(backup);
        var result = await svc.ImportAsync("mock-path", collectionId: 1, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(1, result.FlaggedNoIsbn);
        Assert.Equal(2, result.Imported); // Both are still imported
    }

    private static ParsedBackup BackupOfBooksWithoutIsbn(string title, DateTime entered)
        => new() { Books = [new ParsedBook { RowKey = 1, Title = title, Isbn = null, DateEntered = entered }] };

    private async Task<int> CountBooksAsync()
    {
        await using var db = await _factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        return await db.Books.CountAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task ImportingTheSameBackupTwiceAddsNoBookWithoutAnIsbn()
    {
        var backup = new ParsedBackup
        {
            Books =
            [
                new ParsedBook { RowKey = 1, Title = "Alpha", DateEntered = new DateTime(2020, 5, 17) },
                new ParsedBook { RowKey = 2, Title = "Beta", DateEntered = new DateTime(2020, 5, 17) },
                new ParsedBook { RowKey = 3, Title = "Gamma", Isbn = "978-G", DateEntered = new DateTime(2020, 5, 17) },
            ]
        };

        var first = await CreateImportService(backup).ImportAsync("mock-path", 1, cancellationToken: TestContext.Current.CancellationToken);
        var second = await CreateImportService(backup).ImportAsync("mock-path", 1, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(3, first.Imported);
        Assert.Equal(0, second.Imported);
        Assert.Equal(3, await CountBooksAsync());
    }

    [Fact]
    public async Task ABookWithoutAnIsbnMatchesATitleThatDiffersOnlyInComposition()
    {
        const string composed = "Caf\u00e9";
        const string decomposed = "Cafe\u0301";
        var day = new DateTime(2021, 3, 4);

        await CreateImportService(BackupOfBooksWithoutIsbn(composed, day)).ImportAsync("mock-path", 1, cancellationToken: TestContext.Current.CancellationToken);
        var second = await CreateImportService(BackupOfBooksWithoutIsbn(decomposed, day)).ImportAsync("mock-path", 1, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(0, second.Imported);
        Assert.Equal(1, await CountBooksAsync());
    }

    [Fact]
    public async Task ABookWithoutAnIsbnDoesNotMatchAnotherDay()
    {
        await CreateImportService(BackupOfBooksWithoutIsbn("Alpha", new DateTime(2021, 3, 4))).ImportAsync("mock-path", 1, cancellationToken: TestContext.Current.CancellationToken);
        var second = await CreateImportService(BackupOfBooksWithoutIsbn("Alpha", new DateTime(2021, 3, 5))).ImportAsync("mock-path", 1, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(1, second.Imported);
        Assert.Equal(2, await CountBooksAsync());
    }

    [Fact]
    public async Task AMatchedBookWithoutAnIsbnFollowsTheDuplicatePolicy()
    {
        var day = new DateTime(2021, 3, 4);
        await CreateImportService(BackupOfBooksWithoutIsbn("Alpha", day)).ImportAsync("mock-path", 1, cancellationToken: TestContext.Current.CancellationToken);
        var changed = new ParsedBackup { Books = [new ParsedBook { RowKey = 1, Title = "Alpha", DateEntered = day, Subtitle = "Filled" }] };

        var skipped = await CreateImportService(changed, "Skip").ImportAsync("mock-path", 1, cancellationToken: TestContext.Current.CancellationToken);
        var overwritten = await CreateImportService(changed, "Overwrite").ImportAsync("mock-path", 1, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(1, skipped.Updated);
        Assert.Equal(0, overwritten.Imported);
        Assert.Equal(1, await CountBooksAsync());
        await using var db = await _factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        Assert.Equal("Filled", (await db.Books.SingleAsync(TestContext.Current.CancellationToken)).Subtitle);
    }

    [Fact]
    public async Task ImportAsync_PopulatesForeignKeyFields()
    {
        var book = new ParsedBook
        {
            RowKey = 1,
            Title = "FK Test Book",
            Isbn = "978-FK-001",
            PublisherName = "Test Publisher",
            SeriesName = "Test Series",
            FormatName = "Hardcover",
            LanguageName = "English",
        };
        var backup = new ParsedBackup { Books = [book] };

        var svc = CreateImportService(backup);
        var result = await svc.ImportAsync("mock-path", collectionId: 1, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(1, result.Imported);
        Assert.Empty(result.Messages);

        await using var verifyDb = await _factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        var imported = await verifyDb.Books.FirstAsync(b => b.Isbn == "978-FK-001", TestContext.Current.CancellationToken);

        Assert.NotNull(imported.PublisherId);
        Assert.NotNull(imported.SeriesId);
        Assert.NotNull(imported.FormatId);
        Assert.NotNull(imported.LanguageId);

        // Verify the lookup entities were created
        Assert.True(await verifyDb.Publishers.AnyAsync(p => p.Name == "Test Publisher", TestContext.Current.CancellationToken));
        Assert.True(await verifyDb.Series.AnyAsync(s => s.Name == "Test Series", TestContext.Current.CancellationToken));
        Assert.True(await verifyDb.Formats.AnyAsync(f => f.Name == "Hardcover", TestContext.Current.CancellationToken));
        Assert.True(await verifyDb.Languages.AnyAsync(l => l.Name == "English", TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ImportAsync_CreatesContributorRows()
    {
        var book = new ParsedBook
        {
            RowKey = 1,
            Title = "Contributor Test",
            Isbn = "978-CONTRIB-001",
            ResolvedContributors =
            [
                ("Author", "Jane Doe", "Doe, Jane"),
                ("Illustrator", "John Artist", "Artist, John"),
            ]
        };
        var backup = new ParsedBackup { Books = [book] };

        var svc = CreateImportService(backup);
        var result = await svc.ImportAsync("mock-path", collectionId: 1, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(1, result.Imported);
        Assert.Empty(result.Messages);

        await using var verifyDb = await _factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        var importedBook = await verifyDb.Books.FirstAsync(b => b.Isbn == "978-CONTRIB-001", TestContext.Current.CancellationToken);

        var contributors = await verifyDb.BookContributors
            .Where(bc => bc.BookId == importedBook.BookId)
            .ToListAsync(TestContext.Current.CancellationToken);

        Assert.Equal(2, contributors.Count);
        Assert.True(await verifyDb.People.AnyAsync(p => p.DisplayName == "Jane Doe", TestContext.Current.CancellationToken));
        Assert.True(await verifyDb.People.AnyAsync(p => p.DisplayName == "John Artist", TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ImportAsync_StripsContributorRoleHintsFromReaderwareBackup()
    {
        var book = new ParsedBook
        {
            RowKey = 1,
            Title = "Role Hint Backup",
            Isbn = "978-RW-ROLES-001",
            ResolvedContributors =
            [
                ("BadRole", "Jane Doe (Editor)", "Doe, Jane (Editor)"),
                ("BadRole", "John Smith [Translator]", "Smith, John [Translator]"),
                ("Author", "Alice Writer / Bob Editor (Editor)", "Writer, Alice / Editor, Bob (Editor)")
            ]
        };
        var backup = new ParsedBackup { Books = [book] };

        var svc = CreateImportService(backup);
        var result = await svc.ImportAsync("mock-path", collectionId: 1, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(1, result.Imported);
        Assert.Empty(result.Messages);

        await using var verifyDb = await _factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        var importedBook = await verifyDb.Books.FirstAsync(b => b.Isbn == "978-RW-ROLES-001", TestContext.Current.CancellationToken);

        var contributors = await verifyDb.BookContributors
            .Include(bc => bc.Person)
            .Include(bc => bc.ContributorRole)
            .Where(bc => bc.BookId == importedBook.BookId)
            .ToListAsync(TestContext.Current.CancellationToken);

        Assert.Equal(4, contributors.Count);
        Assert.Contains(contributors, bc => bc.Person?.DisplayName == "Jane Doe" && bc.ContributorRole?.Code == "Editor");
        Assert.Contains(contributors, bc => bc.Person?.DisplayName == "John Smith" && bc.ContributorRole?.Code == "Translator");
        Assert.Contains(contributors, bc => bc.Person?.DisplayName == "Alice Writer" && bc.ContributorRole?.Code == "Author");
        Assert.Contains(contributors, bc => bc.Person?.DisplayName == "Bob Editor" && bc.ContributorRole?.Code == "Editor");
    }

    [Fact]
    public async Task ImportAsync_SplitsBracketedListContributor_FromReaderwareBackup()
    {
        // Bad source data: several authors catalogued into one field as a serialized "[A, B, C]" list. The import
        // must split them into separate people, not import one mangled "[David Smith, …" author.
        var book = new ParsedBook
        {
            RowKey = 1,
            Title = "Bracketed Authors",
            Isbn = "978-RW-BRACKET-001",
            ResolvedContributors =
            [
                ("Author", "[David Smith, Sean McLachlan, Angus Konstam]", "[David Smith, Sean McLachlan, Angus Konstam]")
            ]
        };
        var backup = new ParsedBackup { Books = [book] };

        var svc = CreateImportService(backup);
        var result = await svc.ImportAsync("mock-path", collectionId: 1, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(1, result.Imported);
        Assert.Empty(result.Messages);

        await using var verifyDb = await _factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        var importedBook = await verifyDb.Books.FirstAsync(b => b.Isbn == "978-RW-BRACKET-001", TestContext.Current.CancellationToken);

        var contributors = await verifyDb.BookContributors
            .Include(bc => bc.Person)
            .Include(bc => bc.ContributorRole)
            .Where(bc => bc.BookId == importedBook.BookId)
            .ToListAsync(TestContext.Current.CancellationToken);

        Assert.Equal(3, contributors.Count);
        Assert.All(contributors, bc => Assert.Equal("Author", bc.ContributorRole?.Code));
        Assert.Contains(contributors, bc => bc.Person?.DisplayName == "David Smith");
        Assert.Contains(contributors, bc => bc.Person?.DisplayName == "Sean McLachlan");
        Assert.Contains(contributors, bc => bc.Person?.DisplayName == "Angus Konstam");
    }
            
    [Fact]
    public async Task ImportAsync_CreatesCategoryRows()
    {
        var book = new ParsedBook
        {
            RowKey = 1,
            Title = "Category Test",
            Isbn = "978-CAT-001",
            ResolvedCategoryNames = ["Fiction", "Mystery"]
        };
        var backup = new ParsedBackup { Books = [book] };

        var svc = CreateImportService(backup);
        var result = await svc.ImportAsync("mock-path", collectionId: 1, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(1, result.Imported);
        Assert.Empty(result.Messages);

        await using var verifyDb = await _factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        var importedBook = await verifyDb.Books.FirstAsync(b => b.Isbn == "978-CAT-001", TestContext.Current.CancellationToken);

        var categories = await verifyDb.BookCategories
            .Where(bc => bc.BookId == importedBook.BookId)
            .ToListAsync(TestContext.Current.CancellationToken);

        Assert.Equal(2, categories.Count);
        Assert.True(await verifyDb.Categories.AnyAsync(c => c.Name == "Fiction", TestContext.Current.CancellationToken));
        Assert.True(await verifyDb.Categories.AnyAsync(c => c.Name == "Mystery", TestContext.Current.CancellationToken));
    }

    // Minimal valid JPEG hex: SOI + APP0 JFIF header
    private const string ValidJpegHex = "ffd8ffe000104a46494600010100000100010000";

    [Fact]
    public async Task ImportAsync_MultiImage_WritesAllBookImageRows()
    {
        var book = MakeParsedBook(1, "Multi Image Book", "978-MULTI");
        var backup = new ParsedBackup
        {
            Books = [book],
            FullImagesByRowKey = new Dictionary<int, List<(int ImageIndex, byte[] Data)>>
            {
                [1] =
                [
                    (0, Convert.FromHexString(ValidJpegHex)),
                    (1, Convert.FromHexString(ValidJpegHex))
                ]
            }
        };

        var svc = CreateImportService(backup);
        var result = await svc.ImportAsync("mock-path", collectionId: 1, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(1, result.Imported);
        Assert.Empty(result.Messages);

        await using var verifyDb = await _factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        var importedBook = await verifyDb.Books.FirstAsync(b => b.Isbn == "978-MULTI", TestContext.Current.CancellationToken);
        var images = await verifyDb.BookImages
            .Where(bi => bi.BookId == importedBook.BookId)
            .OrderBy(bi => bi.DisplayOrder)
            .ToListAsync(TestContext.Current.CancellationToken);

        Assert.Equal(2, images.Count);

        var primary = images.First(i => i.DisplayOrder == 0);
        Assert.True(primary.IsPrimary);
        Assert.Equal(0, primary.BookImageTypeId);

        var secondary = images.First(i => i.DisplayOrder == 1);
        Assert.False(secondary.IsPrimary);
        Assert.Equal(0, secondary.BookImageTypeId);
    }

    [Fact]
    public async Task ImportAsync_ThumbnailBesideAFullImage_WritesWithTypeId1AndHighDisplayOrder()
    {
        var book = MakeParsedBook(2, "Thumbnail Book", "978-THUMB");
        var backup = new ParsedBackup
        {
            Books = [book],
            FullImagesByRowKey = new Dictionary<int, List<(int ImageIndex, byte[] Data)>>
            {
                [2] = [(0, Convert.FromHexString(ValidJpegHex))]
            },
            ThumbImagesByRowKey = new Dictionary<int, List<(int ImageIndex, byte[] Data)>>
            {
                [2] =
                [
                    (0, Convert.FromHexString(ValidJpegHex))
                ]
            }
        };

        var svc = CreateImportService(backup);
        var result = await svc.ImportAsync("mock-path", collectionId: 1, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(1, result.Imported);
        Assert.Empty(result.Messages);

        await using var verifyDb = await _factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        var importedBook = await verifyDb.Books.FirstAsync(b => b.Isbn == "978-THUMB", TestContext.Current.CancellationToken);
        var images = await verifyDb.BookImages
            .Where(bi => bi.BookId == importedBook.BookId)
            .ToListAsync(TestContext.Current.CancellationToken);

        var thumbnail = Assert.Single(images, image => image.BookImageTypeId == 1);
        Assert.False(thumbnail.IsPrimary);
        Assert.Equal(1000, thumbnail.DisplayOrder);    // 1000 + imageIndex(0)
        var cover = Assert.Single(images, image => image.BookImageTypeId == 0);
        Assert.True(cover.IsPrimary);
    }

    [Fact]
    public async Task ImportAsync_ThumbnailsAlone_ComeAcrossAsCovers_TheFirstPrimary()
    {
        var book = MakeParsedBook(2, "Thumbnail Book", "978-THUMB");
        var backup = new ParsedBackup
        {
            Books = [book],
            ThumbImagesByRowKey = new Dictionary<int, List<(int ImageIndex, byte[] Data)>>
            {
                [2] = [(0, Convert.FromHexString(ValidJpegHex)), (1, Convert.FromHexString(ValidJpegHex))]
            }
        };

        var svc = CreateImportService(backup);
        var result = await svc.ImportAsync("mock-path", collectionId: 1, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Empty(result.Messages);
        await using var verifyDb = await _factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        var images = await verifyDb.BookImages.OrderBy(image => image.DisplayOrder).ToListAsync(TestContext.Current.CancellationToken);
        Assert.All(images, image => Assert.Equal(0, image.BookImageTypeId));
        Assert.Equal([true, false], images.Select(image => image.IsPrimary));
        Assert.Equal([0, 1], images.Select(image => image.DisplayOrder));
    }

    [Fact]
    public async Task ImportAsync_VolumesAndChapters_WrittenInPostPass()
    {
        var book = MakeParsedBook(10, "Volume Book", "978-VOL");
        var backup = new ParsedBackup
        {
            Books = [book],
            Volumes = [new ParsedVolume(VolumeRowKey: 1, BookRowKey: 10, VolumeNumber: 1, Title: "A volume")],
            Chapters = [new ParsedChapter(ChapterRowKey: 1, VolumeRowKey: 1, ChapterNumber: 1, Title: "A chapter")]
        };

        var svc = CreateImportService(backup);
        var result = await svc.ImportAsync("mock-path", collectionId: 1, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(1, result.Imported);
        Assert.Empty(result.Messages);

        await using var verifyDb = await _factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        var importedBook = await verifyDb.Books.FirstAsync(b => b.Isbn == "978-VOL", TestContext.Current.CancellationToken);

        var volumes = await verifyDb.BookVolumes
            .Where(bv => bv.BookId == importedBook.BookId)
            .ToListAsync(TestContext.Current.CancellationToken);
        Assert.Single(volumes);
        Assert.Equal(1, volumes[0].VolumeNumber);
        Assert.Equal("A volume", volumes[0].Title);

        var chapters = await verifyDb.BookChapters
            .Where(bc => bc.BookVolumeId == volumes[0].BookVolumeId)
            .ToListAsync(TestContext.Current.CancellationToken);
        Assert.Single(chapters);
        Assert.Equal(1, chapters[0].ChapterNumber);
        Assert.Equal("A chapter", chapters[0].Title);
    }

    [Fact]
    public async Task CancellationStopsImportMidway()
    {
        // Create 200+ books to span multiple batches
        var books = Enumerable.Range(1, 220)
            .Select(i => MakeParsedBook(i, $"Book {i}", $"978-{i:D4}"))
            .ToArray();

        var backup = new ParsedBackup { Books = books };
        var svc = CreateImportService(backup);

        using var cts = new CancellationTokenSource();
        // Cancel from the first batch's progress report — the import checks the token between
        // batches, so this stops it mid-run deterministically, with no wall-clock race.
        var cancelOnFirstReport = new SynchronousProgress<ImportProgress>(_ => cts.Cancel());

        var result = await svc.ImportAsync("mock-path", collectionId: 1, progress: cancelOnFirstReport, cancellationToken: cts.Token);

        Assert.True(result.WasCancelled);
        // Some books should exist, but not all
        await using var verifyDb = await _factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        var count = await verifyDb.Books.CountAsync(TestContext.Current.CancellationToken);
        Assert.InRange(count, 1, 219);
    }

    // Unlike Progress<T>, reports inline on the caller's thread, so the test's cancel takes
    // effect before the next batch starts.
    private sealed class SynchronousProgress<T> : IProgress<T>
    {
        private readonly Action<T> _onReport;
        public SynchronousProgress(Action<T> onReport) => _onReport = onReport;
        public void Report(T value) => _onReport(value);
    }

    [Fact]
    public async Task FailedBook_IsReportedByTitleAndItsExceptionOnlyLogged()
    {
        var backup = new ParsedBackup { Books = [MakeParsedBook(1, "Doomed Title", "978-DOOMED")] };
        var logger = new CapturingLogger<ImportService>();
        var svc = new ImportService(_factory, new MockBackupParser(backup), new StubSettingsService("Skip"), logger);

        // A collection that does not exist makes the book's own save fail.
        var result = await svc.ImportAsync("mock-path", collectionId: 987654, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(new ImportMessage(ImportMessageKind.BookFailed, Book: "Doomed Title"), Assert.Single(result.Messages));
        var logged = Assert.Single(logger.Entries, entry => entry.Exception is not null && entry.Message.Contains("Doomed Title"));
        Assert.DoesNotContain(logged.Exception!.Message, "Doomed Title");
    }

    [Fact]
    public async Task FailedBatch_IsReportedByNumberAndItsExceptionOnlyLogged()
    {
        var backup = new ParsedBackup { Books = [MakeParsedBook(1, "Alpha", "978-A")] };
        var logger = new CapturingLogger<ImportService>();
        var svc = new ImportService(
            new FailingFactory(_factory), new MockBackupParser(backup), new StubSettingsService("Skip"), logger);

        var result = await svc.ImportAsync("mock-path", collectionId: 1, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(new ImportMessage(ImportMessageKind.BatchFailed, Value: "1"), Assert.Single(result.Messages));
        Assert.Contains(logger.Entries, entry => entry.Exception?.Message == FailingFactory.FailureText);
    }

    [Fact]
    public async Task FailedCoverImages_AreReportedByTitleAndTheBookIsKept()
    {
        var book = MakeParsedBook(1, "Cover Trouble", "978-COVER");
        var backup = new ParsedBackup
        {
            Books = [book],
            FullImagesByRowKey = { [1] = [(0, null!)] },
        };
        var logger = new CapturingLogger<ImportService>();
        var svc = new ImportService(_factory, new MockBackupParser(backup), new StubSettingsService("Skip"), logger);

        var result = await svc.ImportAsync("mock-path", collectionId: 1, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(1, result.Imported);
        Assert.Equal(new ImportMessage(ImportMessageKind.CoverImageFailed, Book: "Cover Trouble"), Assert.Single(result.Messages));
        Assert.Contains(logger.Entries, entry => entry.Exception is not null && entry.Message.Contains("Cover Trouble"));
    }

    [Fact]
    public async Task ARetryThatRunsOutDuringThePictures_FailsTheBook_NotItsPictures()
    {
        var backup = new ParsedBackup
        {
            Books = [MakeParsedBook(1, "Unlucky", "978-RETRY")],
            FullImagesByRowKey = { [1] = [(0, [0x89, 0x50, 0x4E, 0x47])] },
        };
        var options = new DbContextOptionsBuilder<BookDbContext>()
            .UseBookDbSqlite($"Data Source={_dbPath}")
            .UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking)
            .AddInterceptors(new RetriesRunOutOnPictures())
            .Options;
        var svc = new ImportService(
            new TestBookDbContextFactory(options), new MockBackupParser(backup), new StubSettingsService("Skip"),
            NullLogger<ImportService>.Instance);

        var result = await svc.ImportAsync("mock-path", collectionId: 1, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(new ImportMessage(ImportMessageKind.BookFailed, Book: "Unlucky"), Assert.Single(result.Messages));
    }

    /// <summary>Fails every save that writes a picture as a retrying strategy does once its retries are spent.</summary>
    private sealed class RetriesRunOutOnPictures : SaveChangesInterceptor
    {
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default) =>
            eventData.Context!.ChangeTracker.Entries<BookImage>().Any(entry => entry.State == EntityState.Added)
                ? throw new RetryLimitExceededException("The retries ran out.", new TimeoutException())
                : ValueTask.FromResult(result);
    }

    /// <summary>Hands out a context for the setup phase, then throws, so the first batch fails as a whole.</summary>
    private sealed class FailingFactory(TestBookDbContextFactory inner) : IDbContextFactory<BookDbContext>
    {
        public const string FailureText = "the batch's own failure";
        private int _created;

        public BookDbContext CreateDbContext() => inner.CreateDbContext();

        public Task<BookDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
            => ++_created == 1
                ? inner.CreateDbContextAsync(cancellationToken)
                : throw new InvalidOperationException(FailureText);
    }
}

/// <summary>
/// Test helper: returns a pre-built ParsedBackup without reading any files.
/// </summary>
internal sealed class MockBackupParser(ParsedBackup backup) : IBackupParser
{
    private readonly ParsedBackup _backup = backup;

    public Task<ParsedBackup> ParseAsync(string path, CancellationToken ct = default)
        => Task.FromResult(_backup);
}
