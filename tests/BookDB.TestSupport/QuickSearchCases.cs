using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using BookDB.Data.DbContexts;
using BookDB.Data.Interfaces;
using BookDB.Logic.Books;
using BookDB.Logic.Import;
using BookDB.Logic.Library;
using BookDB.Logic.Lookups;
using BookDB.Models.Configuration;
using BookDB.Models.Entities;
using BookDB.Models.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace BookDB.TestSupport;

/// <summary>
/// Quick search's cases, which every engine's class inherits so none passes a weaker set: every term must match,
/// each through the book's own text, a person on the book or one of its chapters, its series or its publisher; a
/// person through any of the six columns kept for them; within the selected collections; and under a new name right
/// after an edit, merge, delete, import or restore. Each test gets a library of its own, so a result is compared
/// whole.
/// </summary>
public abstract class QuickSearchCases : IAsyncLifetime
{
    private ServiceProvider? _services;
    private readonly string _workFolder = TestTemp.NewPath(".quick-search");

    /// <summary>Why the engine cannot run here, or null when it can.</summary>
    protected virtual string? SkipReason => null;

    /// <summary>
    /// A new, migrated, empty library on the engine, its provider registered with an <see cref="IDataChangeTracker"/>
    /// and the <see cref="AppSettings"/> its backup strategy reads.
    /// </summary>
    protected abstract Task<ServiceProvider> CreateLibraryAsync(CancellationToken cancellationToken);

    protected static CancellationToken Token => TestContext.Current.CancellationToken;

    private IDbContextFactory<BookDbContext> Factory => _services!.GetRequiredService<IDbContextFactory<BookDbContext>>();

    private BookSearchService Search => new(Factory, _services!.GetRequiredService<IBookSearchProvider>());

    private LookupManagementService Lookups => new(Factory, _services!.GetRequiredService<ILookupNameMatcher>());

    public async ValueTask InitializeAsync()
    {
        if (SkipReason is null)
            _services = await CreateLibraryAsync(Token);
    }

    public virtual async ValueTask DisposeAsync()
    {
        if (_services is not null)
            await _services.DisposeAsync();
        if (Directory.Exists(_workFolder))
            Directory.Delete(_workFolder, recursive: true);
    }

    private void SkipUnlessAvailable() => Assert.SkipWhen(SkipReason is not null, SkipReason ?? string.Empty);

    private async Task<int[]> FindAsync(string query) => [.. (await Search.SearchBookIdsAsync(query, Token)).Order()];

    private sealed record PersonRow(string DisplayName, string SortName)
    {
        public string? Bio { get; init; }
        public string? BirthPlace { get; init; }
        public string? DeathPlace { get; init; }
        public string? Website { get; init; }
    }

    private static PersonRow Named(string displayName, string sortName) => new(displayName, sortName);

    private async Task<int> AddBookAsync(
        string title, PersonRow? author = null, string? series = null, string? publisher = null,
        PersonRow? chapterAuthor = null, int? collectionId = null)
    {
        await using var dbContext = await Factory.CreateDbContextAsync(Token);
        var roleId = await dbContext.ContributorRoles.Where(role => role.Code == "Author").Select(role => role.ContributorRoleId).SingleAsync(Token);
        var book = new Book { Title = title };
        if (collectionId is { } collection) book.CollectionId = collection;
        if (series is not null)
            book.Series = await dbContext.Series.AsTracking().SingleOrDefaultAsync(stored => stored.Name == series, Token) ?? new Series { Name = series };
        if (publisher is not null)
            book.Publisher = await dbContext.Publishers.AsTracking().SingleOrDefaultAsync(stored => stored.Name == publisher, Token) ?? new Publisher { Name = publisher };
        dbContext.Books.Add(book);
        await dbContext.SaveChangesAsync(Token);

        if (author is not null)
        {
            dbContext.BookContributors.Add(new BookContributor { BookId = book.BookId, PersonId = await PersonIdAsync(dbContext, author), ContributorRoleId = roleId });
            await dbContext.SaveChangesAsync(Token);
        }

        if (chapterAuthor is not null)
        {
            var chapter = new BookChapter { ChapterNumber = 1, Title = "The first story" };
            dbContext.BookVolumes.Add(new BookVolume { BookId = book.BookId, VolumeNumber = 1, Chapters = [chapter] });
            await dbContext.SaveChangesAsync(Token);
            dbContext.Add(new BookChapterContributor
            {
                BookChapterId = chapter.BookChapterId, PersonId = await PersonIdAsync(dbContext, chapterAuthor), ContributorRoleId = roleId,
            });
            await dbContext.SaveChangesAsync(Token);
        }

        return book.BookId;
    }

    private static async Task<int> PersonIdAsync(BookDbContext dbContext, PersonRow row)
    {
        var existing = await dbContext.People.Where(stored => stored.DisplayName == row.DisplayName).Select(stored => (int?)stored.PersonId).SingleOrDefaultAsync(Token);
        if (existing is { } id) return id;
        var person = new Person
        {
            DisplayName = row.DisplayName, SortName = row.SortName, Bio = row.Bio, BirthPlace = row.BirthPlace,
            DeathPlace = row.DeathPlace, Website = row.Website,
        };
        dbContext.People.Add(person);
        await dbContext.SaveChangesAsync(Token);
        return person.PersonId;
    }

    private async Task<int> PersonIdAsync(string displayName)
    {
        await using var dbContext = await Factory.CreateDbContextAsync(Token);
        return await dbContext.People.Where(person => person.DisplayName == displayName).Select(person => person.PersonId).SingleAsync(Token);
    }

    private async Task<int> SeriesIdAsync(string name)
    {
        await using var dbContext = await Factory.CreateDbContextAsync(Token);
        return await dbContext.Series.Where(series => series.Name == name).Select(series => series.SeriesId).SingleAsync(Token);
    }

    private async Task<int> PublisherIdAsync(string name)
    {
        await using var dbContext = await Factory.CreateDbContextAsync(Token);
        return await dbContext.Publishers.Where(publisher => publisher.Name == name).Select(publisher => publisher.PublisherId).SingleAsync(Token);
    }

    private static readonly PersonRow JanBerglin = Named("Jan Berglin", "Berglin, Jan");
    private static readonly PersonRow JanGuillou = Named("Jan Guillou", "Guillou, Jan");

    [Fact]
    public async Task EveryTermMayMatchWithinOnePersonsName()
    {
        SkipUnlessAvailable();
        var first = await AddBookAsync("Morgonkaffe", JanBerglin);
        var second = await AddBookAsync("Kvällsmys", JanBerglin);
        await AddBookAsync("Ondskan", JanGuillou);

        Assert.Equal([first, second], await FindAsync("berglin"));
        Assert.Equal([first, second], await FindAsync("jan berglin"));
    }

    [Fact]
    public async Task OneTermMayMatchThePersonAndAnotherTheTitle()
    {
        SkipUnlessAvailable();
        var wanted = await AddBookAsync("Tecknare i Sverige", JanBerglin);
        await AddBookAsync("Morgonkaffe", JanBerglin);
        await AddBookAsync("Tecknare förr", JanGuillou);

        Assert.Equal([wanted], await FindAsync("berglin tecknare"));
    }

    [Fact]
    public async Task ASeriesNameFindsItsBooks()
    {
        SkipUnlessAvailable();
        var comet = await AddBookAsync("Kometen kommer", series: "Mumintrollen");
        await AddBookAsync("Ondskan");

        Assert.Equal([comet], await FindAsync("mumintrollen"));
    }

    [Fact]
    public async Task APublisherNameFindsItsBooks()
    {
        SkipUnlessAvailable();
        var published = await AddBookAsync("Ondskan", publisher: "Piratförlaget");
        await AddBookAsync("Morgonkaffe", publisher: "Galago");

        Assert.Equal([published], await FindAsync("piratförlaget"));
    }

    [Fact]
    public async Task ATwoLetterNameFindsItsBooks()
    {
        SkipUnlessAvailable();
        var bos = await AddBookAsync("Sommarnatt", Named("Bo Lindberg", "Lindberg, Bo"));
        await AddBookAsync("Vinterdag", Named("Lisa Ek", "Ek, Lisa"));

        Assert.Equal([bos], await FindAsync("bo"));
    }

    [Fact]
    public async Task AWordTooCommonForTheServersIndexStillMatches()
    {
        SkipUnlessAvailable();
        var wanted = await AddBookAsync("Emma", series: "The Classics", publisher: "The Folio Society");
        await AddBookAsync("Ondskan", publisher: "Folio");

        Assert.Equal([wanted], await FindAsync("the folio"));
        Assert.Equal([wanted], await FindAsync("The Classics"));
    }

    [Fact]
    public async Task TermsMayBeSeparatedByAnyWhitespace()
    {
        SkipUnlessAvailable();
        var book = await AddBookAsync("Morgonkaffe", JanBerglin);

        Assert.Equal([book], await FindAsync("berglin\tmorgonkaffe"));
        Assert.Equal([book], await FindAsync("berglin\r\nmorgonkaffe"));
    }

    [Fact]
    public async Task APersonOnAChapterFindsTheBook()
    {
        SkipUnlessAvailable();
        var anthology = await AddBookAsync("Svenska noveller", chapterAuthor: Named("Hjalmar Söderberg", "Söderberg, Hjalmar"));
        await AddBookAsync("Doktor Glas");

        Assert.Equal([anthology], await FindAsync("söderberg"));
    }

    public static TheoryData<string> PersonColumns => ["SortName", "Bio", "BirthPlace", "DeathPlace", "Website"];

    [Theory]
    [MemberData(nameof(PersonColumns))]
    public async Task EveryColumnKeptForAPersonFindsTheirBooks(string column)
    {
        SkipUnlessAvailable();
        const string word = "Kvarnholmen";
        var person = column switch
        {
            "SortName" => Named("Tove Jansson", word),
            "Bio" => Named("Tove Jansson", "Jansson, Tove") with { Bio = $"Grew up on {word}." },
            "BirthPlace" => Named("Tove Jansson", "Jansson, Tove") with { BirthPlace = word },
            "DeathPlace" => Named("Tove Jansson", "Jansson, Tove") with { DeathPlace = word },
            "Website" => Named("Tove Jansson", "Jansson, Tove") with { Website = $"https://{word.ToLowerInvariant()}.example.org/tove" },
            _ => throw new ArgumentOutOfRangeException(nameof(column), column, null),
        };
        var book = await AddBookAsync("Sommarboken", person);
        await AddBookAsync("Ondskan", JanGuillou);

        Assert.Equal([book], await FindAsync("kvarnholmen"));
    }

    [Fact]
    public async Task APersonMatchStaysWithinTheSelectedCollections()
    {
        SkipUnlessAvailable();
        var other = await Lookups.AddCollectionAsync("Lånade", Token);
        int home;
        await using (var dbContext = await Factory.CreateDbContextAsync(Token))
            home = await dbContext.Collections.Where(collection => collection.CollectionId != other).Select(collection => collection.CollectionId).FirstAsync(Token);
        var athome = await AddBookAsync("Morgonkaffe", JanBerglin, collectionId: home);
        await AddBookAsync("Kvällsmys", JanBerglin, collectionId: other);

        var (rows, _, _) = await new BookService(Factory).GetBooksAsync(
            new HashSet<int> { home }, await Search.SearchBookIdsAsync("jan berglin", Token), null, null, true, 0, 100, false, Token);

        Assert.Equal([athome], rows.Select(row => row.BookId));
    }

    /// <summary>Books that tie on the sorted column come in one order, so paging neither repeats nor drops one.</summary>
    [Theory]
    [InlineData("Title", true)]
    [InlineData("Title", false)]
    [InlineData("AuthorDisplay", true)]
    [InlineData("AuthorDisplay", false)]
    [InlineData("SeriesDisplay", true)]
    [InlineData("SeriesDisplay", false)]
    [InlineData("PublisherName", true)]
    [InlineData("PublisherName", false)]
    [InlineData("Year", true)]
    [InlineData("Year", false)]
    [InlineData("FormatName", true)]
    [InlineData("FormatName", false)]
    [InlineData("LoanedToName", true)]
    [InlineData("LoanedToName", false)]
    public async Task BooksTiedOnTheSort_ArePagedEachOnce(string sortColumn, bool sortAscending)
    {
        SkipUnlessAvailable();
        var cancellationToken = Token;
        var bookIds = new List<int>();
        await using (var dbContext = await Factory.CreateDbContextAsync(cancellationToken))
        {
            for (var i = 0; i < 7; i++)
            {
                var book = new Book { Title = "Dune" };
                dbContext.Books.Add(book);
                await dbContext.SaveChangesAsync(cancellationToken);
                bookIds.Add(book.BookId);
            }
        }

        var paged = new List<int>();
        for (var skip = 0; skip < bookIds.Count; skip += 2)
        {
            var (books, _, _) = await new BookService(Factory).GetBooksAsync(
                collectionIds: null, searchBookIds: null, facetFilters: null,
                sortColumn: sortColumn, sortAscending: sortAscending, skip: skip, take: 2, ct: cancellationToken);
            paged.AddRange(books.Select(book => book.BookId));
        }

        Assert.Equal(bookIds, paged);
    }

    [Fact]
    public async Task ABookWithTwoAuthors_SortsAndReadsByTheirOrder_NotTheOrderTheyWereStored()
    {
        SkipUnlessAvailable();
        var cancellationToken = Token;
        var coAuthored = await AddBookAsync("Written together");
        var single = await AddBookAsync("Written alone", Named("Mia Mellan", "Mellan, Mia"));
        var tied = await AddBookAsync("Written side by side");
        await using (var dbContext = await Factory.CreateDbContextAsync(cancellationToken))
        {
            var roleId = await dbContext.ContributorRoles.Where(role => role.Code == "Author").Select(role => role.ContributorRoleId).SingleAsync(cancellationToken);
            async Task AddAuthorAsync(int bookId, PersonRow author, int sortOrder)
            {
                dbContext.BookContributors.Add(new BookContributor
                {
                    BookId = bookId, PersonId = await PersonIdAsync(dbContext, author), ContributorRoleId = roleId, SortOrder = sortOrder,
                });
                await dbContext.SaveChangesAsync(cancellationToken);
            }

            // The second author is stored first: the order is the book's, not the rows'.
            await AddAuthorAsync(coAuthored, Named("Zelda Sist", "Sist, Zelda"), 1);
            await AddAuthorAsync(coAuthored, Named("Adam Först", "Först, Adam"), 0);
            // One place for both, as a person merge can leave: the one stored first comes first.
            await AddAuthorAsync(tied, Named("Ulla Före", "Före, Ulla"), 0);
            await AddAuthorAsync(tied, Named("Bert Efter", "Efter, Bert"), 0);
        }

        var (books, _, _) = await new BookService(Factory).GetBooksAsync(
            collectionIds: null, searchBookIds: null, facetFilters: null,
            sortColumn: "AuthorDisplay", sortAscending: true, skip: 0, take: 10, ct: cancellationToken);

        Assert.Equal([coAuthored, single, tied], books.Select(book => book.BookId));
        Assert.Equal("Adam Först, Zelda Sist", books[0].AuthorDisplay);
        Assert.Equal("Ulla Före, Bert Efter", books[2].AuthorDisplay);
    }

    [Fact]
    public async Task APersonIsFoundUnderTheirNewNameAfterAnEdit()
    {
        SkipUnlessAvailable();
        var book = await AddBookAsync("Morgonkaffe", Named("Jan Berglund", "Berglund, Jan"));

        await Lookups.UpdatePersonAsync(await PersonIdAsync("Jan Berglund"), "Jan Berglin", "Berglin, Jan", Token);

        Assert.Equal([book], await FindAsync("jan berglin"));
        Assert.Empty(await FindAsync("berglund"));
    }

    [Fact]
    public async Task APersonIsFoundByTheirNewBioAfterAnEdit()
    {
        SkipUnlessAvailable();
        var book = await AddBookAsync("Morgonkaffe", JanBerglin);

        await Lookups.UpdatePersonBioAsync(await PersonIdAsync("Jan Berglin"), "Tecknare från Göteborg.", null, null, null, null, null, Token);

        Assert.Equal([book], await FindAsync("göteborg"));
    }

    [Fact]
    public async Task ASeriesAndAPublisherAreFoundUnderTheirNewNamesAfterARename()
    {
        SkipUnlessAvailable();
        var book = await AddBookAsync("Kometen kommer", series: "Muminböckerna", publisher: "Schildts");

        await Lookups.RenameSeriesAsync(await SeriesIdAsync("Muminböckerna"), "Mumintrollen", Token);
        await Lookups.RenamePublisherAsync(await PublisherIdAsync("Schildts"), "Förlaget", Token);

        Assert.Equal([book], await FindAsync("mumintrollen"));
        Assert.Equal([book], await FindAsync("förlaget"));
        Assert.Empty(await FindAsync("muminböckerna"));
        Assert.Empty(await FindAsync("schildts"));
    }

    [Fact]
    public async Task AMergedPersonSeriesAndPublisherFindTheMergedBooksUnderTheKeptName()
    {
        SkipUnlessAvailable();
        var kept = await AddBookAsync("Morgonkaffe", JanBerglin, series: "Berglins", publisher: "Galago");
        var merged = await AddBookAsync("Kvällsmys", Named("J. Berglin", "Berglin, J."), series: "Berglin-serien", publisher: "Galago förlag");

        await Lookups.MergePersonsAsync(await PersonIdAsync("J. Berglin"), await PersonIdAsync("Jan Berglin"), Token);
        await Lookups.MergeSeriesAsync(await SeriesIdAsync("Berglin-serien"), await SeriesIdAsync("Berglins"), Token);
        await Lookups.MergePublishersAsync(await PublisherIdAsync("Galago förlag"), await PublisherIdAsync("Galago"), Token);

        Assert.Equal([kept, merged], await FindAsync("jan berglin"));
        Assert.Equal([kept, merged], await FindAsync("berglins"));
        Assert.Equal([kept, merged], await FindAsync("galago"));
        Assert.Empty(await FindAsync("serien"));
        Assert.Empty(await FindAsync("förlag"));
    }

    [Fact]
    public async Task ADeletedPersonFindsNothingAndTheOthersStillFindTheirBooks()
    {
        SkipUnlessAvailable();
        var book = await AddBookAsync("Morgonkaffe", JanBerglin);
        var unused = await Lookups.AddPersonAsync("Jan Stenmark", "Stenmark, Jan", Token);

        await Lookups.DeletePersonAsync(unused, Token);

        Assert.Empty(await FindAsync("stenmark"));
        Assert.Equal([book], await FindAsync("jan"));
    }

    private sealed class OneBackup(ParsedBackup backup) : IBackupParser
    {
        public Task<ParsedBackup> ParseAsync(string path, CancellationToken cancellationToken = default) => Task.FromResult(backup);
    }

    private sealed class SkipDuplicates : ISettingsService
    {
        public Task<string?> GetAsync(string key, CancellationToken ct = default) =>
            Task.FromResult<string?>(key == "Import.OverwritePolicy" ? "Skip" : null);

        public Task SetAsync(string key, string? value, CancellationToken ct = default) => Task.CompletedTask;
    }

    [Fact]
    public async Task AnImportedBookIsFoundByItsPersonSeriesAndPublisher()
    {
        SkipUnlessAvailable();
        await AddBookAsync("Ondskan", JanGuillou);
        int collectionId;
        await using (var dbContext = await Factory.CreateDbContextAsync(Token))
            collectionId = await dbContext.Collections.Select(collection => collection.CollectionId).FirstAsync(Token);
        var backup = new ParsedBackup
        {
            Books =
            [
                new ParsedBook
                {
                    RowKey = 1, Title = "Morgonkaffe", PublisherName = "Galago", SeriesName = "Berglins",
                    ResolvedContributors = [("Author", "Jan Berglin", "Berglin, Jan")],
                },
            ],
        };

        var result = await new ImportService(Factory, new OneBackup(backup), new SkipDuplicates(), NullLogger<ImportService>.Instance)
            .ImportAsync("backup", collectionId, cancellationToken: Token);

        Assert.Empty(result.Messages);
        int imported;
        await using (var dbContext = await Factory.CreateDbContextAsync(Token))
            imported = await dbContext.Books.Where(book => book.Title == "Morgonkaffe").Select(book => book.BookId).SingleAsync(Token);
        Assert.Equal([imported], await FindAsync("jan berglin"));
        Assert.Equal([imported], await FindAsync("galago"));
        Assert.Equal([imported], await FindAsync("berglins"));
    }

    [Fact]
    public async Task ARestoredLibraryIsFoundByThePersonSeriesAndPublisherItHeld()
    {
        SkipUnlessAvailable();
        var book = await AddBookAsync("Morgonkaffe", JanBerglin, series: "Berglins", publisher: "Galago");
        var backupService = new BackupService(Factory, _services!.GetRequiredService<AppSettings>(), new LookupService(Factory),
            _services!.GetRequiredService<IDataChangeTracker>(), _services!.GetRequiredService<IBackupStrategy>());
        Directory.CreateDirectory(_workFolder);
        var archive = await backupService.BackupCsvArchiveAsync(_workFolder, Token, explicitFileName: "library.zip");
        await Lookups.UpdatePersonAsync(await PersonIdAsync("Jan Berglin"), "Lasse Åberg", "Åberg, Lasse", Token);
        await Lookups.RenameSeriesAsync(await SeriesIdAsync("Berglins"), "Sällskapsresan", Token);
        await Lookups.RenamePublisherAsync(await PublisherIdAsync("Galago"), "Bonniers", Token);

        var restore = new CsvArchiveRestoreService(Factory, _services!.GetRequiredService<IIdentitySequenceResync>(), backupService);
        var result = await restore.RestoreAsync(archive, _workFolder, ct: Token);

        Assert.True(result.Data.AllCountsMatch, $"failed at {result.Data.FailedTable}: {result.Data.ErrorMessage}");
        Assert.Equal([book], await FindAsync("jan berglin"));
        Assert.Equal([book], await FindAsync("berglins"));
        Assert.Equal([book], await FindAsync("galago"));
        Assert.Empty(await FindAsync("åberg"));
        Assert.Empty(await FindAsync("sällskapsresan"));
        Assert.Empty(await FindAsync("bonniers"));
    }
}
