using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using BookDB.Data.DbContexts;
using BookDB.Data.Interfaces;
using BookDB.Data.Sqlite;
using BookDB.Logic.Books;
using BookDB.Logic.Cataloguing;
using BookDB.Logic.Companion;
using BookDB.Logic.Import;
using BookDB.Logic.Tests.Import;
using BookDB.Logic.Lookups;
using BookDB.Models.Entities;
using BookDB.Models.Enums;
using BookDB.Models.Metadata;
using BookDB.TestSupport;
using DbUp;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace BookDB.Logic.Tests.Text;

/// <summary>
/// A decomposed "å" ("a" plus a combining ring) written through each path that brings text into the library
/// is stored composed (NFC), and a decomposed search term finds the composed title. Read back by ordinal
/// comparison, so the two forms never pass for each other.
/// </summary>
public sealed class ComposedTextWritePathsTests : IDisposable
{
    private const string Composed = "Från";
    private const string Decomposed = "Från";
    private const string Isbn13 = "9780306406157";

    private readonly string _dbPath;
    private readonly TestBookDbContextFactory _factory;

    public ComposedTextWritePathsTests()
    {
        _dbPath = Path.Combine(TestTemp.Root, $"bookdb_composed_text_{Guid.NewGuid():N}.db");
        var connectionString = $"Data Source={_dbPath}";

        var upgrader = SqliteExtensions.SqliteDatabase(DeployChanges.To, connectionString)
            .WithScriptsEmbeddedInAssembly(
                Assembly.GetAssembly(typeof(SqliteDbUpRunner))!,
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

    public void Dispose() => SqliteTestDatabase.Delete(_dbPath);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private LookupManagementService Lookups() => new(_factory, new SqliteLookupNameMatcher());

    private async Task<T> ReadAsync<T>(Func<BookDbContext, Task<T>> query)
    {
        await using var db = await _factory.CreateDbContextAsync(Token);
        return await query(db);
    }

    private async Task<int> AuthorRoleIdAsync() =>
        await ReadAsync(db => db.ContributorRoles.Where(r => r.Code == "Author")
            .Select(r => r.ContributorRoleId).SingleAsync(Token));

    private static BookMetadata Metadata(string title, string? publisher = null, string? series = null,
        params string[] authors) =>
        new(title, null, authors, publisher, null, null, Isbn13, null, null, null, series, null, "Test");

    // ---------------------------------------------------------------------------
    // The editor
    // ---------------------------------------------------------------------------

    [Fact]
    public async Task Editor_AddedBook_IsStoredComposed()
    {
        var book = await new BookService(_factory).AddBookAsync(
            new Book { Title = Decomposed, Comments = Decomposed }, Token);

        var stored = await ReadAsync(db => db.Books.SingleAsync(b => b.BookId == book.BookId, Token));
        Assert.Equal(Composed, stored.Title);
        Assert.Equal(Composed, stored.Comments);
    }

    [Fact]
    public async Task Editor_UpdatedBook_IsStoredComposed()
    {
        var service = new BookService(_factory);
        var book = await service.AddBookAsync(new Book { Title = "Placeholder" }, Token);

        book.Title = Decomposed;
        await service.UpdateBookAsync(book, Token);

        Assert.Equal(Composed, await ReadAsync(db => db.Books.Where(b => b.BookId == book.BookId)
            .Select(b => b.Title).SingleAsync(Token)));
    }

    [Fact]
    public async Task Editor_DecomposedContributor_ReusesTheComposedPerson()
    {
        var service = new BookService(_factory);
        var personId = await Lookups().AddPersonAsync(Composed, ct: Token);
        var book = await service.AddBookAsync(new Book { Title = "With a contributor" }, Token);

        await service.UpdateBookContributorsAsync(book.BookId, [new ContributorEntry(Decomposed, await AuthorRoleIdAsync())], Token);

        var contributorIds = await ReadAsync(db => db.BookContributors.Where(bc => bc.BookId == book.BookId)
            .Select(bc => bc.PersonId).ToListAsync(Token));
        Assert.Equal([personId], contributorIds);
        Assert.Equal(1, await ReadAsync(db => db.People.CountAsync(Token)));
    }

    // ---------------------------------------------------------------------------
    // Import
    // ---------------------------------------------------------------------------

    private sealed class FixedPolicySettings : ISettingsService
    {
        public Task<string?> GetAsync(string key, CancellationToken ct = default) =>
            Task.FromResult<string?>(key == "Import.OverwritePolicy" ? "Skip" : null);

        public Task SetAsync(string key, string? value, CancellationToken ct = default) => Task.CompletedTask;
    }

    private Task<ImportResult> ImportAsync(params ParsedBook[] books) =>
        new ImportService(_factory, new MockBackupParser(new ParsedBackup { Books = books }),
                new FixedPolicySettings(), NullLogger<ImportService>.Instance)
            .ImportAsync("backup", collectionId: 1, cancellationToken: Token);

    [Fact]
    public async Task Import_DecomposedBook_IsStoredComposed()
    {
        var result = await ImportAsync(new ParsedBook
        {
            RowKey = 1,
            Title = Decomposed,
            Isbn = Isbn13,
            PublisherName = Decomposed + " förlag",
            ResolvedContributors = [("Author", Decomposed + " Författare", "Författare, " + Decomposed)],
            ResolvedCategoryNames = [Decomposed + " kategori"],
        });

        Assert.Empty(result.Messages);
        Assert.Equal(Composed, await ReadAsync(db => db.Books.Select(b => b.Title).SingleAsync(Token)));
        Assert.Equal(Composed + " förlag", await ReadAsync(db => db.Books.Select(b => b.Publisher!.Name).SingleAsync(Token)));
        Assert.Equal(Composed + " Författare", await ReadAsync(db => db.People.Select(p => p.DisplayName).SingleAsync(Token)));
        Assert.Contains(Composed + " kategori", await ReadAsync(db => db.Categories.Select(c => c.Name).ToListAsync(Token)));
    }

    [Fact]
    public async Task Import_DecomposedAndComposedNames_BecomeOneRowEach()
    {
        var result = await ImportAsync(
            new ParsedBook
            {
                RowKey = 1, Title = "First", Isbn = "9780306406157", PublisherName = Decomposed,
                ResolvedContributors = [("Author", Decomposed, Decomposed)],
            },
            new ParsedBook
            {
                RowKey = 2, Title = "Second", Isbn = "9781861972712", PublisherName = Composed,
                ResolvedContributors = [("Author", Composed, Composed)],
            });

        Assert.Empty(result.Messages);
        Assert.Equal(2, result.Imported);
        Assert.Equal([Composed], await ReadAsync(db => db.Books.Select(b => b.Publisher!.Name).Distinct().ToListAsync(Token)));
        Assert.Equal([Composed], await ReadAsync(db => db.People.Select(p => p.DisplayName).ToListAsync(Token)));
    }

    // ---------------------------------------------------------------------------
    // Lookup
    // ---------------------------------------------------------------------------

    [Fact]
    public async Task Lookup_AddedBook_IsStoredComposed()
    {
        var book = await new BookMetadataService(_factory).AddBookFromMetadataAsync(
            Metadata(Decomposed, publisher: Decomposed, series: Decomposed, Decomposed), null, 1, Token);

        var stored = await ReadAsync(db => db.Books.Include(b => b.Publisher).Include(b => b.Series)
            .SingleAsync(b => b.BookId == book.BookId, Token));
        Assert.Equal(Composed, stored.Title);
        Assert.Equal(Composed, stored.Publisher!.Name);
        Assert.Equal(Composed, stored.Series!.Name);
        Assert.Equal(Composed, await ReadAsync(db => db.People.Select(p => p.DisplayName).SingleAsync(Token)));
    }

    [Fact]
    public async Task Lookup_DecomposedPublisher_FindsTheComposedOne()
    {
        var publisherId = await Lookups().AddPublisherAsync(Composed, Token);

        var book = await new BookMetadataService(_factory).AddBookFromMetadataAsync(
            Metadata("A title", publisher: Decomposed), null, 1, Token);

        Assert.Equal(publisherId, book.PublisherId);
        Assert.Equal(1, await ReadAsync(db => db.Publishers.CountAsync(p => p.Name == Composed || p.Name == Decomposed, Token)));
    }

    // ---------------------------------------------------------------------------
    // Companion intake
    // ---------------------------------------------------------------------------

    private sealed class NothingRunsProcessor : IBatchQueueProcessor
    {
        public bool IsPaused => false;
        public Task EnqueueAsync(IReadOnlyList<BatchQueueItem> items, bool priority = false) => Task.CompletedTask;
        public Task<IReadOnlyList<BatchQueueItem>> ReloadPendingFromDatabaseAsync(CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<BatchQueueItem>>([]);
        public IDisposable Attend(int itemId) => throw new NotSupportedException();
        public bool IsAttended(int itemId) => false;
        public Task CancelBatchAsync() => Task.CompletedTask;
        public Task PauseAsync() => Task.CompletedTask;
        public void Resume() { }
        public Task StopAsync(CancellationToken ct) => Task.CompletedTask;
    }

    [Fact]
    public async Task CompanionIntake_RecataloguedBook_IsStoredComposed()
    {
        // The intake itself writes only the ISBN; the text arrives when the queued recatalog applies the lookup.
        var metadata = new BookMetadataService(_factory);
        var intake = new CompanionIntakeService(_factory, metadata, new BatchQueueService(_factory),
            new NothingRunsProcessor(), NullLogger<CompanionIntakeService>.Instance);
        var created = await intake.IntakeAsync(new CompanionScanItem("item-1", Isbn13, []), Token);
        Assert.Equal(CompanionIntakeOutcome.Created, created.Outcome);

        await metadata.UpdateBookFromMetadataAsync(created.BookId!.Value,
            Metadata(Decomposed, publisher: Decomposed, authors: Decomposed), null, Token);

        var stored = await ReadAsync(db => db.Books.Include(b => b.Publisher)
            .SingleAsync(b => b.BookId == created.BookId, Token));
        Assert.Equal(Composed, stored.Title);
        Assert.Equal(Composed, stored.Publisher!.Name);
        Assert.Equal(Composed, await ReadAsync(db => db.People.Select(p => p.DisplayName).SingleAsync(Token)));
    }

    // ---------------------------------------------------------------------------
    // Person entry, and the ExecuteUpdate sites that set text
    // ---------------------------------------------------------------------------

    private Task<Person> PersonAsync(int personId) =>
        ReadAsync(db => db.People.SingleAsync(p => p.PersonId == personId, Token));

    [Fact]
    public async Task PersonEntry_AddedPerson_IsStoredComposed()
    {
        var personId = await Lookups().AddPersonAsync(Decomposed, Decomposed + ", sorterad", Token);

        var person = await PersonAsync(personId);
        Assert.Equal(Composed, person.DisplayName);
        Assert.Equal(Composed + ", sorterad", person.SortName);
    }

    [Fact]
    public async Task PersonEntry_UpdatedPerson_IsStoredComposed()
    {
        var personId = await Lookups().AddPersonAsync("Placeholder", ct: Token);

        await Lookups().UpdatePersonAsync(personId, Decomposed, Decomposed + ", sorterad", Token);

        var person = await PersonAsync(personId);
        Assert.Equal(Composed, person.DisplayName);
        Assert.Equal(Composed + ", sorterad", person.SortName);
    }

    [Fact]
    public async Task PersonEntry_UpdatedBio_IsStoredComposed()
    {
        var personId = await Lookups().AddPersonAsync("Placeholder", ct: Token);

        await Lookups().UpdatePersonBioAsync(personId, Decomposed, Decomposed, Decomposed, Decomposed, Decomposed,
            Decomposed, Token);

        var person = await PersonAsync(personId);
        Assert.All(new[] { person.Bio, person.BirthDate, person.BirthPlace, person.DeathDate, person.DeathPlace,
            person.Website }, value => Assert.Equal(Composed, value));
    }

    [Fact]
    public async Task PersonCleanup_AppliedProposal_IsStoredComposed()
    {
        var personId = await Lookups().AddPersonAsync("Placeholder", ct: Token);

        await Lookups().ApplyPersonNameCleanupAsync(
            [new CleanupProposal(personId, "Placeholder", "Placeholder", Decomposed, Decomposed + ", sorterad")], Token);

        var person = await PersonAsync(personId);
        Assert.Equal(Composed, person.DisplayName);
        Assert.Equal(Composed + ", sorterad", person.SortName);
    }

    [Fact]
    public async Task RenamedLookup_IsStoredComposed()
    {
        var publisherId = await Lookups().AddPublisherAsync("Placeholder", Token);

        await Lookups().RenamePublisherAsync(publisherId, Decomposed, Token);

        Assert.Equal(Composed, await ReadAsync(db => db.Publishers.Where(p => p.PublisherId == publisherId)
            .Select(p => p.Name).SingleAsync(Token)));
    }

    [Fact]
    public async Task AddedLookup_DecomposedTwinOfAnExistingName_IsADuplicate()
    {
        await Lookups().AddPublisherAsync(Composed, Token);

        await Assert.ThrowsAsync<InvalidOperationException>(() => Lookups().AddPublisherAsync(Decomposed, Token));
    }

    [Fact]
    public async Task UpdatedSavedSearch_IsStoredComposed()
    {
        var service = new BookService(_factory);
        var search = new SavedSearch { Name = "Placeholder", QueryJson = "{}" };
        await service.AddSavedSearchAsync(search, Token);

        search.Name = Decomposed;
        search.QueryJson = $"{{\"text\":\"{Decomposed}\"}}";
        await service.UpdateSavedSearchAsync(search, Token);

        var stored = (await service.GetSavedSearchesAsync(Token)).Single();
        Assert.Equal(Composed, stored.Name);
        Assert.Equal($"{{\"text\":\"{Composed}\"}}", stored.QueryJson);
    }

    [Fact]
    public async Task UpdatedQueueStatus_IsStoredComposed()
    {
        var queue = new BatchQueueService(_factory);
        var item = await queue.EnqueueAsync(Isbn13, null, ct: Token);

        await queue.UpdateStatusAsync(item.BatchQueueItemId, BatchStatus.Done, $"{{\"title\":\"{Decomposed}\"}}",
            ct: Token);

        Assert.Equal($"{{\"title\":\"{Composed}\"}}", await ReadAsync(db => db.BatchQueueItems
            .Where(i => i.BatchQueueItemId == item.BatchQueueItemId).Select(i => i.ResultJson).SingleAsync(Token)));
    }

    // ---------------------------------------------------------------------------
    // Search
    // ---------------------------------------------------------------------------

    private BookSearchService Search() => new(_factory, new SqliteBookSearchProvider(_factory));

    // SQLite's full-text index folds the two forms itself, so the quick search finds the title there even
    // uncomposed; what reaches each engine's provider is checked here.
    private sealed class RecordingSearchProvider : IBookSearchProvider
    {
        public List<string> Terms { get; } = [];

        public Task<IReadOnlyList<int>> SearchBookIdsAsync(string rawQuery, CancellationToken ct)
        {
            Terms.Add(rawQuery);
            return Task.FromResult<IReadOnlyList<int>>([]);
        }

        public Expression<Func<Book, bool>>? BuildTextPredicate(string field, SearchOperator op, string value)
        {
            Terms.Add(value);
            return book => true;
        }

        public Expression<Func<Book, bool>>? BuildRelationPredicate(SearchField field, SearchOperator op, string value)
        {
            Terms.Add(value);
            return book => true;
        }
    }

    [Fact]
    public async Task Search_HandsEveryProviderAComposedTerm()
    {
        var provider = new RecordingSearchProvider();
        var search = new BookSearchService(_factory, provider);

        await search.SearchBookIdsAsync(Decomposed, Token);
        await search.SearchByConditionsAsync(
            [
                new SearchCondition(SearchField.Title, SearchOperator.Contains, Decomposed),
                new SearchCondition(SearchField.Publisher, SearchOperator.Equals, Decomposed),
            ],
            "OR", Token);

        Assert.Equal([Composed, Composed, Composed], provider.Terms);
    }

    [Fact]
    public async Task QuickSearch_DecomposedTerm_FindsTheComposedTitle()
    {
        var service = new BookService(_factory);
        var book = await service.AddBookAsync(new Book { Title = Composed + " och tillbaka" }, Token);
        await service.AddBookAsync(new Book { Title = "Something else" }, Token);

        var ids = await Search().SearchBookIdsAsync(Decomposed, Token);

        Assert.Equal([book.BookId], ids);
    }

    [Fact]
    public async Task AdvancedSearch_DecomposedTerm_FindsTheComposedTitle()
    {
        var service = new BookService(_factory);
        var book = await service.AddBookAsync(new Book { Title = Composed + " och tillbaka" }, Token);
        await service.AddBookAsync(new Book { Title = "Something else" }, Token);

        var ids = await Search().SearchByConditionsAsync(
            [new SearchCondition(SearchField.Title, SearchOperator.Contains, Decomposed)], "AND", Token);

        Assert.Equal([(long)book.BookId], ids);
    }
}
