using BookDB.Data.Sqlite;
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using BookDB.Data.DbContexts;
using BookDB.Logic.Lookups;
using BookDB.Models.Entities;
using DbUp;
using Microsoft.EntityFrameworkCore;
using Xunit;
using BookDB.TestSupport;

namespace BookDB.Logic.Tests.Lookups;

public sealed class LookupManagementServiceTests : IDisposable
{
    private readonly string _dbPath;
    private readonly TestBookDbContextFactory _factory;
    private readonly LookupManagementService _sut;

    public LookupManagementServiceTests()
    {
        _dbPath = Path.Combine(TestTemp.Root, $"bookdb_lookupmgmt_test_{Guid.NewGuid():N}.db");
        var connectionString = $"Data Source={_dbPath}";

        var upgrader = SqliteExtensions.SqliteDatabase(DeployChanges.To, connectionString)
            .WithScriptsEmbeddedInAssembly(
                Assembly.GetAssembly(typeof(BookDB.Data.Sqlite.SqliteDbUpRunner))!,
                name => name.Contains(".Migrations."))
            .LogToNowhere()
            .Build();
        var result = upgrader.PerformUpgrade();
        if (!result.Successful) throw new InvalidOperationException($"Migration failed: {result.Error}");

        var options = new DbContextOptionsBuilder<BookDbContext>()
            .UseBookDbSqlite(connectionString)
            .UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking)
            .Options;
        _factory = new TestBookDbContextFactory(options);
        _sut = new LookupManagementService(_factory, new BookDB.Data.Sqlite.SqliteLookupNameMatcher());
    }

    public void Dispose()
    {
        SqliteTestDatabase.Delete(_dbPath);
    }

    // -----------------------------------------------------------------------
    // Case-insensitive duplicate detection
    // -----------------------------------------------------------------------

    [Fact]
    public async Task AddCollectionAsync_RejectsCaseInsensitiveDuplicate()
    {
        var ct = TestContext.Current.CancellationToken;
        await _sut.AddCollectionAsync("MyShelf", ct);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => _sut.AddCollectionAsync("myshelf", ct));
    }

    [Fact]
    public async Task AddPublisherAsync_RejectsCaseInsensitiveDuplicate()
    {
        var ct = TestContext.Current.CancellationToken;
        await _sut.AddPublisherAsync("Penguin", ct);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => _sut.AddPublisherAsync("PENGUIN", ct));
    }

    [Fact]
    public async Task AddPublisherAsync_RejectsCaseInsensitiveDuplicate_WithNonAsciiUppercase()
    {
        // "ÅSA" and "Åsa" differ only in ASCII case. NOCASE folds the ASCII letters (Å stays Å on
        // both sides) and treats them as the same name. A ToLower() comparison would miss this on
        // SQLite: lower() leaves the column's Å alone while C# folds the parameter's Å to å.
        var ct = TestContext.Current.CancellationToken;
        await _sut.AddPublisherAsync("ÅSA", ct);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => _sut.AddPublisherAsync("Åsa", ct));
    }

    [Fact]
    public async Task RenamePublisherAsync_RejectsRenameToCaseInsensitiveDuplicate()
    {
        var ct = TestContext.Current.CancellationToken;
        await _sut.AddPublisherAsync("Penguin", ct);
        var vintageId = await _sut.AddPublisherAsync("Vintage", ct);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => _sut.RenamePublisherAsync(vintageId, "penguin", ct));
    }

    // -----------------------------------------------------------------------
    // Helper: seed using a fresh tracking context
    // -----------------------------------------------------------------------

    private BookDbContext GetTrackingContext()
    {
        var opts = new DbContextOptionsBuilder<BookDbContext>()
            .UseBookDbSqlite($"Data Source={_dbPath}")
            .Options;
        return new BookDbContext(opts);
    }

    private async Task<int> SeedPublisherAsync(string name, CancellationToken ct)
    {
        await using var db = GetTrackingContext();
        var pub = new Publisher { Name = name };
        db.Publishers.Add(pub);
        await db.SaveChangesAsync(ct);
        return pub.PublisherId;
    }

    private async Task<int> SeedPersonAsync(string displayName, CancellationToken ct, string sortName = "")
    {
        await using var db = GetTrackingContext();
        var p = new Person { DisplayName = displayName, SortName = string.IsNullOrEmpty(sortName) ? displayName : sortName };
        db.People.Add(p);
        await db.SaveChangesAsync(ct);
        return p.PersonId;
    }

    private async Task<int> SeedContributorRoleAsync(CancellationToken ct)
    {
        await using var db = GetTrackingContext();
        var existing = await db.ContributorRoles.FirstOrDefaultAsync(r => r.Code == "Author", ct);
        if (existing is not null) return existing.ContributorRoleId;
        var role = new ContributorRole { Code = "Author", DisplayName = "Author" };
        db.ContributorRoles.Add(role);
        await db.SaveChangesAsync(ct);
        return role.ContributorRoleId;
    }

    private async Task<int> SeedBookAsync(CancellationToken ct, int? publisherId = null, int? seriesId = null,
        int? locationId = null, int? ownerId = null, int? languageId = null, string title = "Test Book")
    {
        await using var db = GetTrackingContext();
        var book = new Book
        {
            Title = title,
            PublisherId = publisherId,
            SeriesId = seriesId,
            LocationId = locationId,
            OwnerId = ownerId,
            LanguageId = languageId
        };
        db.Books.Add(book);
        await db.SaveChangesAsync(ct);
        return book.BookId;
    }

    private async Task SeedBookContributorAsync(int bookId, int personId, int roleId, CancellationToken ct)
    {
        await using var db = GetTrackingContext();
        var bc = new BookContributor { BookId = bookId, PersonId = personId, ContributorRoleId = roleId, SortOrder = 1 };
        db.BookContributors.Add(bc);
        await db.SaveChangesAsync(ct);
    }

    private async Task<int> SeedChapterAsync(int bookId, CancellationToken ct)
    {
        await using var db = GetTrackingContext();
        var chapter = new BookChapter { ChapterNumber = 1 };
        db.BookVolumes.Add(new BookVolume { BookId = bookId, VolumeNumber = 1, Chapters = { chapter } });
        await db.SaveChangesAsync(ct);
        return chapter.BookChapterId;
    }

    private async Task SeedChapterContributorAsync(int chapterId, int personId, int roleId, CancellationToken ct)
    {
        await using var db = GetTrackingContext();
        db.BookChapterContributors.Add(new BookChapterContributor { BookChapterId = chapterId, PersonId = personId, ContributorRoleId = roleId });
        await db.SaveChangesAsync(ct);
    }

    // -----------------------------------------------------------------------
    // Count tests
    // -----------------------------------------------------------------------

    [Fact]
    public async Task GetPublisherBookCountAsync_ReturnsCorrectCount()
    {
        var ct = TestContext.Current.CancellationToken;
        var pubId = await SeedPublisherAsync("Penguin", ct);
        await SeedBookAsync(ct, publisherId: pubId, title: "Book 1");
        await SeedBookAsync(ct, publisherId: pubId, title: "Book 2");
        await SeedBookAsync(ct, publisherId: pubId, title: "Book 3");

        var count = await _sut.GetPublisherBookCountAsync(pubId, ct);

        Assert.Equal(3, count);
    }

    [Fact]
    public async Task GetPublisherBookCountAsync_UnusedPublisher_ReturnsZero()
    {
        var ct = TestContext.Current.CancellationToken;
        var pubId = await SeedPublisherAsync("Unused", ct);
        var count = await _sut.GetPublisherBookCountAsync(pubId, ct);
        Assert.Equal(0, count);
    }

    [Fact]
    public async Task GetPersonBookContributionCountAsync_ReturnsCorrectCount()
    {
        var ct = TestContext.Current.CancellationToken;
        var personId = await SeedPersonAsync("Stephen King", ct);
        var roleId = await SeedContributorRoleAsync(ct);
        for (var i = 0; i < 5; i++)
        {
            var bookId = await SeedBookAsync(ct, title: $"Book {i}");
            await SeedBookContributorAsync(bookId, personId, roleId, ct);
        }

        var count = await _sut.GetPersonBookContributionCountAsync(personId, ct);

        Assert.Equal(5, count);
    }

    // -----------------------------------------------------------------------
    // Rename tests
    // -----------------------------------------------------------------------

    [Fact]
    public async Task RenamePublisherAsync_UpdatesName()
    {
        var ct = TestContext.Current.CancellationToken;
        var pubId = await SeedPublisherAsync("Old Name", ct);

        await _sut.RenamePublisherAsync(pubId, "New Name", ct);

        await using var db = GetTrackingContext();
        var pub = await db.Publishers.FindAsync([pubId], ct);
        Assert.Equal("New Name", pub!.Name);
    }

    [Fact]
    public async Task RenamePublisherAsync_DuplicateName_Throws()
    {
        var ct = TestContext.Current.CancellationToken;
        await SeedPublisherAsync("Existing", ct);
        var pubId = await SeedPublisherAsync("Other", ct);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => _sut.RenamePublisherAsync(pubId, "Existing", ct));
        Assert.Contains("Publisher", ex.Message);
        Assert.Contains("already exists", ex.Message);
    }

    [Fact]
    public async Task RenamePublisherAsync_DuplicateNameCaseInsensitive_Throws()
    {
        var ct = TestContext.Current.CancellationToken;
        await SeedPublisherAsync("Existing", ct);
        var pubId = await SeedPublisherAsync("Other", ct);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => _sut.RenamePublisherAsync(pubId, "EXISTING", ct));
    }

    [Fact]
    public async Task RenamePublisherAsync_EmptyName_Throws()
    {
        var ct = TestContext.Current.CancellationToken;
        var pubId = await SeedPublisherAsync("Some Publisher", ct);

        var ex = await Assert.ThrowsAsync<ArgumentException>(
            () => _sut.RenamePublisherAsync(pubId, "", ct));
        Assert.Contains("empty", ex.Message);
    }

    [Fact]
    public async Task RenamePublisherAsync_WhitespaceName_Throws()
    {
        var ct = TestContext.Current.CancellationToken;
        var pubId = await SeedPublisherAsync("Some Publisher", ct);

        await Assert.ThrowsAsync<ArgumentException>(
            () => _sut.RenamePublisherAsync(pubId, "   ", ct));
    }

    // -----------------------------------------------------------------------
    // Delete tests
    // -----------------------------------------------------------------------

    [Fact]
    public async Task DeletePublisherAsync_WhenUnreferenced_RemovesRow()
    {
        var ct = TestContext.Current.CancellationToken;
        var pubId = await SeedPublisherAsync("Unreferenced", ct);

        await _sut.DeletePublisherAsync(pubId, ct);

        await using var db = GetTrackingContext();
        var pub = await db.Publishers.FindAsync([pubId], ct);
        Assert.Null(pub);
    }

    [Fact]
    public async Task DeletePublisherAsync_WhenReferenced_Throws()
    {
        var ct = TestContext.Current.CancellationToken;
        var pubId = await SeedPublisherAsync("Used Publisher", ct);
        await SeedBookAsync(ct, publisherId: pubId);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => _sut.DeletePublisherAsync(pubId, ct));
        Assert.Contains("Cannot delete Publisher", ex.Message);
        Assert.Contains("1 books", ex.Message);
    }

    [Fact]
    public async Task DeletePersonAsync_WhenUnreferenced_RemovesRow()
    {
        var ct = TestContext.Current.CancellationToken;
        var personId = await SeedPersonAsync("Alice", ct);

        await _sut.DeletePersonAsync(personId, ct);

        await using var db = GetTrackingContext();
        var person = await db.People.FindAsync([personId], ct);
        Assert.Null(person);
    }

    [Fact]
    public async Task DeletePersonAsync_WhenReferenced_Throws()
    {
        var ct = TestContext.Current.CancellationToken;
        var personId = await SeedPersonAsync("Bob", ct);
        var roleId = await SeedContributorRoleAsync(ct);
        var bookId = await SeedBookAsync(ct, title: "Bob's Book");
        await SeedBookContributorAsync(bookId, personId, roleId, ct);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => _sut.DeletePersonAsync(personId, ct));
        Assert.Contains("Cannot delete Person", ex.Message);
        Assert.Contains("1 books", ex.Message);
    }

    // -----------------------------------------------------------------------
    // Merge tests
    // -----------------------------------------------------------------------

    [Fact]
    public async Task MergePublishersAsync_RepointsAllBooksAndDeletesSource()
    {
        var ct = TestContext.Current.CancellationToken;
        var sourceId = await SeedPublisherAsync("Source Publisher", ct);
        var targetId = await SeedPublisherAsync("Target Publisher", ct);
        await SeedBookAsync(ct, publisherId: sourceId, title: "Book A");
        await SeedBookAsync(ct, publisherId: sourceId, title: "Book B");

        await _sut.MergePublishersAsync(sourceId, targetId, ct);

        await using var db = GetTrackingContext();
        var sourceExists = await db.Publishers.AnyAsync(p => p.PublisherId == sourceId, ct);
        var booksAtTarget = await db.Books.CountAsync(b => b.PublisherId == targetId, ct);
        Assert.False(sourceExists);
        Assert.Equal(2, booksAtTarget);
    }

    /// <summary>A target category of more books than SQLite takes as parameters in one statement.</summary>
    [Fact]
    public async Task MergeCategoriesAsync_IntoACategoryOfManyBooks_KeepsOneRowPerBook()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        int sourceId, targetId;
        await using (var dbContext = GetTrackingContext())
        {
            var source = new Category { Name = "Source" };
            var target = new Category { Name = "Target" };
            dbContext.Categories.AddRange(source, target);
            await dbContext.SaveChangesAsync(cancellationToken);
            (sourceId, targetId) = (source.CategoryId, target.CategoryId);
            await dbContext.Database.ExecuteSqlAsync($"""
                WITH RECURSIVE number(n) AS (SELECT 1 UNION ALL SELECT n + 1 FROM number WHERE n < 33001)
                INSERT INTO Book (BookId, Title) SELECT n, 'Book ' || n FROM number
                """, cancellationToken);
            await dbContext.Database.ExecuteSqlAsync(
                $"INSERT INTO BookCategory (BookId, CategoryId) SELECT BookId, {targetId} FROM Book WHERE BookId <= 33000",
                cancellationToken);
            await dbContext.Database.ExecuteSqlAsync(
                $"INSERT INTO BookCategory (BookId, CategoryId) SELECT BookId, {sourceId} FROM Book WHERE BookId <= 600 OR BookId >= 33000",
                cancellationToken);
        }

        await _sut.MergeCategoriesAsync(sourceId, targetId, cancellationToken);

        await using var reader = GetTrackingContext();
        Assert.False(await reader.Categories.AnyAsync(c => c.CategoryId == sourceId, cancellationToken));
        Assert.Equal(33001, await reader.BookCategories.CountAsync(bookCategory => bookCategory.CategoryId == targetId, cancellationToken));
        Assert.Equal(33001, await reader.BookCategories.CountAsync(cancellationToken));
    }

    [Fact]
    public async Task MergePublishersAsync_SourceEqualsTarget_NoOp()
    {
        var ct = TestContext.Current.CancellationToken;
        var pubId = await SeedPublisherAsync("Same Publisher", ct);
        await SeedBookAsync(ct, publisherId: pubId, title: "Test Book");

        await _sut.MergePublishersAsync(pubId, pubId, ct);

        await using var db = GetTrackingContext();
        var pub = await db.Publishers.FindAsync([pubId], ct);
        Assert.NotNull(pub);
    }

    [Fact]
    public async Task MergePersonsAsync_RepointsContributorsAndDeletesSource()
    {
        var ct = TestContext.Current.CancellationToken;
        var sourceId = await SeedPersonAsync("Source Person", ct);
        var targetId = await SeedPersonAsync("Target Person", ct);
        var roleId = await SeedContributorRoleAsync(ct);
        var bookId = await SeedBookAsync(ct, title: "Contributed Book");
        await SeedBookContributorAsync(bookId, sourceId, roleId, ct);

        await _sut.MergePersonsAsync(sourceId, targetId, ct);

        await using var db = GetTrackingContext();
        var sourceExists = await db.People.AnyAsync(p => p.PersonId == sourceId, ct);
        var targetContrib = await db.BookContributors.CountAsync(bc => bc.PersonId == targetId && bc.BookId == bookId, ct);
        Assert.False(sourceExists);
        Assert.Equal(1, targetContrib);
    }

    [Fact]
    public async Task MergePersonsAsync_DeduplicatesOnRoleCollision()
    {
        var ct = TestContext.Current.CancellationToken;
        var sourceId = await SeedPersonAsync("Source Author", ct);
        var targetId = await SeedPersonAsync("Target Author", ct);
        var roleId = await SeedContributorRoleAsync(ct);
        var bookId = await SeedBookAsync(ct, title: "Shared Book");
        // Both source and target are already authors on the same book
        await SeedBookContributorAsync(bookId, sourceId, roleId, ct);
        await SeedBookContributorAsync(bookId, targetId, roleId, ct);

        await _sut.MergePersonsAsync(sourceId, targetId, ct);

        await using var db = GetTrackingContext();
        var rowCount = await db.BookContributors.CountAsync(
            bc => bc.PersonId == targetId && bc.BookId == bookId && bc.ContributorRoleId == roleId, ct);
        Assert.Equal(1, rowCount);
    }

    [Fact]
    public async Task MergePersonsAsync_FillsTheKeptPersonsEmptyDetails_AndKeepsTheRest()
    {
        var ct = TestContext.Current.CancellationToken;
        var sourceId = await SeedPersonAsync("Source Person", ct);
        var targetId = await SeedPersonAsync("Target Person", ct);
        await _sut.UpdatePersonBioAsync(sourceId, "Source bio", "1775", "Steventon", "1817", "Winchester", "https://source.example", ct);
        await _sut.UpdatePersonBioAsync(targetId, "Target bio", null, "", " ", null, "https://target.example", ct);

        await _sut.MergePersonsAsync(sourceId, targetId, ct);

        Assert.Equal(
            new PersonBioData("Target bio", "1775", "Steventon", "1817", "Winchester", "https://target.example"),
            await _sut.GetPersonBioAsync(targetId, ct));
    }

    [Fact]
    public async Task MergePersonsAsync_IntoAPersonWhoIsGone_Throws_AndKeepsTheOther()
    {
        var ct = TestContext.Current.CancellationToken;
        var sourceId = await SeedPersonAsync("Source Person", ct);

        await Assert.ThrowsAsync<InvalidOperationException>(() => _sut.MergePersonsAsync(sourceId, sourceId + 1000, ct));

        await using var db = GetTrackingContext();
        Assert.True(await db.People.AnyAsync(p => p.PersonId == sourceId, ct));
    }

    [Fact]
    public async Task MergePersonsAsync_SourceEqualsTarget_NoOp()
    {
        var ct = TestContext.Current.CancellationToken;
        var personId = await SeedPersonAsync("Same Person", ct);

        await _sut.MergePersonsAsync(personId, personId, ct);

        await using var db = GetTrackingContext();
        var person = await db.People.FindAsync([personId], ct);
        Assert.NotNull(person);
    }

    // -----------------------------------------------------------------------
    // A person who is part of a chapter
    // -----------------------------------------------------------------------

    [Fact]
    public async Task GetPersonBookContributionCountAsync_CountsABookOnce_WhetherThePersonIsInTheBookOrInItsChapters()
    {
        var ct = TestContext.Current.CancellationToken;
        var personId = await SeedPersonAsync("Ada Lovelace", ct);
        var roleId = await SeedContributorRoleAsync(ct);
        var bookAndChapter = await SeedBookAsync(ct, title: "Book and chapter");
        await SeedBookContributorAsync(bookAndChapter, personId, roleId, ct);
        await SeedChapterContributorAsync(await SeedChapterAsync(bookAndChapter, ct), personId, roleId, ct);
        var twoChapters = await SeedBookAsync(ct, title: "Two chapters");
        await SeedChapterContributorAsync(await SeedChapterAsync(twoChapters, ct), personId, roleId, ct);
        await SeedChapterContributorAsync(await SeedChapterAsync(twoChapters, ct), personId, roleId, ct);
        var otherPerson = await SeedPersonAsync("Someone Else", ct);
        await SeedChapterContributorAsync(await SeedChapterAsync(await SeedBookAsync(ct, title: "Not hers"), ct), otherPerson, roleId, ct);

        var count = await _sut.GetPersonBookContributionCountAsync(personId, ct);

        Assert.Equal(2, count);
    }

    [Fact]
    public async Task DeletePersonAsync_WhenUsedOnlyByAChapter_Throws_AndKeepsThePerson()
    {
        var ct = TestContext.Current.CancellationToken;
        var personId = await SeedPersonAsync("Chapter Only", ct);
        var roleId = await SeedContributorRoleAsync(ct);
        var chapterId = await SeedChapterAsync(await SeedBookAsync(ct, title: "Anthology"), ct);
        await SeedChapterContributorAsync(chapterId, personId, roleId, ct);

        Assert.Equal(1, await _sut.GetPersonBookContributionCountAsync(personId, ct));
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => _sut.DeletePersonAsync(personId, ct));
        Assert.Contains("1 books", ex.Message);

        await using var db = GetTrackingContext();
        Assert.True(await db.People.AnyAsync(p => p.PersonId == personId, ct));
    }

    [Fact]
    public async Task MergePersonsAsync_RepointsChapterContributors_AndDeduplicatesOnRoleCollision()
    {
        var ct = TestContext.Current.CancellationToken;
        var sourceId = await SeedPersonAsync("Source Author", ct);
        var targetId = await SeedPersonAsync("Target Author", ct);
        var roleId = await SeedContributorRoleAsync(ct);
        var bookId = await SeedBookAsync(ct, title: "Anthology");
        var onlySource = await SeedChapterAsync(bookId, ct);
        var both = await SeedChapterAsync(bookId, ct);
        await SeedChapterContributorAsync(onlySource, sourceId, roleId, ct);
        await SeedChapterContributorAsync(both, sourceId, roleId, ct);
        await SeedChapterContributorAsync(both, targetId, roleId, ct);

        await _sut.MergePersonsAsync(sourceId, targetId, ct);

        await using var db = GetTrackingContext();
        Assert.False(await db.People.AnyAsync(p => p.PersonId == sourceId, ct));
        var rows = await db.BookChapterContributors.OrderBy(cc => cc.BookChapterId).ToListAsync(ct);
        Assert.Equal([onlySource, both], rows.Select(cc => cc.BookChapterId));
        Assert.All(rows, cc => Assert.Equal(targetId, cc.PersonId));
    }

    [Fact]
    public async Task ApplySplitProposalAsync_RepointsChapterContributorsToNewPersons()
    {
        var ct = TestContext.Current.CancellationToken;
        var originalId = await SeedPersonAsync("Smith, John / Jones, Mary", ct);
        var roleId = await SeedContributorRoleAsync(ct);
        var chapterId = await SeedChapterAsync(await SeedBookAsync(ct, title: "Anthology"), ct);
        await SeedChapterContributorAsync(chapterId, originalId, roleId, ct);
        var proposal = new SplitProposal(
            originalId,
            "Smith, John / Jones, Mary",
            [new SplitFragment("Smith, John", "Smith, John"), new SplitFragment("Jones, Mary", "Jones, Mary")]);

        await _sut.ApplySplitProposalAsync([proposal], ct);

        await using var db = GetTrackingContext();
        Assert.False(await db.People.AnyAsync(p => p.PersonId == originalId, ct));
        var names = await db.BookChapterContributors
            .Where(cc => cc.BookChapterId == chapterId && cc.ContributorRoleId == roleId)
            .Select(cc => cc.Person!.DisplayName)
            .OrderBy(name => name)
            .ToListAsync(ct);
        Assert.Equal(["Jones, Mary", "Smith, John"], names);
    }

    // -----------------------------------------------------------------------
    // Cleanup scan/apply tests
    // -----------------------------------------------------------------------

    [Fact]
    public async Task ScanPersonNameCleanupAsync_ExcludesUnchangedPersons()
    {
        var ct = TestContext.Current.CancellationToken;
        await SeedPersonAsync("Alice", ct);
        await SeedPersonAsync("by Alice.", ct);

        var (proposals, _, _) = await _sut.ScanPersonNameCleanupAsync(ct);

        Assert.Single(proposals);
        Assert.Equal("by Alice.", proposals[0].CurrentDisplayName);
        Assert.Equal("Alice", proposals[0].ProposedDisplayName);
    }

    [Fact]
    public async Task ScanPersonNameCleanupAsync_GeneratesCorrectSortName()
    {
        var ct = TestContext.Current.CancellationToken;
        await SeedPersonAsync("by Stephen King.", ct);

        var (proposals, _, _) = await _sut.ScanPersonNameCleanupAsync(ct);

        Assert.Single(proposals);
        Assert.Equal("King, Stephen", proposals[0].SuggestedSortName);
    }

    [Fact]
    public async Task ApplyPersonNameCleanupAsync_UpdatesDisplayNameAndSortName()
    {
        var ct = TestContext.Current.CancellationToken;
        var personId = await SeedPersonAsync("by Jane Smith (editor).", ct);

        var (proposals, _, _) = await _sut.ScanPersonNameCleanupAsync(ct);
        await _sut.ApplyPersonNameCleanupAsync(proposals, ct);

        await using var db = GetTrackingContext();
        var person = await db.People.FindAsync([personId], ct);
        Assert.Equal("Jane Smith", person!.DisplayName);
        Assert.Equal("Smith, Jane", person.SortName);
    }

    [Fact]
    public async Task ApplyPersonNameCleanupAsync_UnlistedPersonUntouched()
    {
        var ct = TestContext.Current.CancellationToken;
        await SeedPersonAsync("Alice", ct);
        await SeedPersonAsync("by Jane Smith.", ct);

        var (proposals, _, _) = await _sut.ScanPersonNameCleanupAsync(ct);
        var filtered = proposals.Where(p => p.CurrentDisplayName == "by Jane Smith.").ToList().AsReadOnly();
        await _sut.ApplyPersonNameCleanupAsync(filtered, ct);

        await using var db = GetTrackingContext();
        var alice = await db.People.FirstOrDefaultAsync(p => p.DisplayName == "Alice", ct);
        Assert.NotNull(alice);
    }

    // -----------------------------------------------------------------------
    // Cleanup ignores (persisted proposal fingerprints)
    // -----------------------------------------------------------------------

    [Fact]
    public async Task IgnoredRename_ExcludedOnReScan_AndReportedInCount()
    {
        var ct = TestContext.Current.CancellationToken;
        await SeedPersonAsync("by Alice.", ct);

        var (before, _, ignoredBefore) = await _sut.ScanPersonNameCleanupAsync(ct);
        Assert.Single(before);
        Assert.Equal(0, ignoredBefore);

        await _sut.AddCleanupIgnoreAsync(before[0], ct);

        var (after, _, ignoredAfter) = await _sut.ScanPersonNameCleanupAsync(ct);
        Assert.Empty(after);
        Assert.Equal(1, ignoredAfter);
    }

    [Fact]
    public async Task IgnoredRename_ResurfacesWhenThePersonChanges()
    {
        var ct = TestContext.Current.CancellationToken;
        var personId = await SeedPersonAsync("by Alice.", ct);

        var (props, _, _) = await _sut.ScanPersonNameCleanupAsync(ct);
        await _sut.AddCleanupIgnoreAsync(props[0], ct);
        Assert.Empty((await _sut.ScanPersonNameCleanupAsync(ct)).Renames);

        // A different dirty value derives a different proposal, so the fingerprint no longer matches the ignore.
        await _sut.UpdatePersonAsync(personId, "by Bob.", "by Bob.", ct);

        var (after, _, ignored) = await _sut.ScanPersonNameCleanupAsync(ct);
        Assert.Single(after);
        Assert.Equal("Bob", after[0].ProposedDisplayName);
        Assert.Equal(0, ignored);
    }

    [Fact]
    public async Task IgnoredRename_ResurfacesWhenOnlyTheSortNameChanges()
    {
        var ct = TestContext.Current.CancellationToken;
        // Display name is already clean; only the sort name is "wrong" (no comma), so the only proposed
        // change is the sort-name correction.
        var personId = await SeedPersonAsync("Alice Anderson", ct, sortName: "Alice Anderson");

        var (props, _, _) = await _sut.ScanPersonNameCleanupAsync(ct);
        Assert.Single(props);
        await _sut.AddCleanupIgnoreAsync(props[0], ct);
        Assert.Empty((await _sut.ScanPersonNameCleanupAsync(ct)).Renames);

        // The display name never changes; only the current sort name does. The re-derived proposal
        // (ProposedDisplayName/SuggestedSortName) is identical to before, so the fingerprint must fold in
        // the current sort name for this to resurface.
        await _sut.UpdatePersonAsync(personId, "Alice Anderson", "Anderson Alice", ct);

        var (after, _, ignored) = await _sut.ScanPersonNameCleanupAsync(ct);
        Assert.Single(after);
        Assert.Equal("Anderson, Alice", after[0].SuggestedSortName);
        Assert.Equal(0, ignored);
    }

    [Fact]
    public async Task IgnoredSplit_ExcludedOnReScan_ForTheWholeGroup()
    {
        var ct = TestContext.Current.CancellationToken;
        await SeedPersonAsync("Alice; Bob", ct);

        var (_, splits, _) = await _sut.ScanPersonNameCleanupAsync(ct);
        Assert.Single(splits);

        await _sut.AddCleanupIgnoreAsync(splits[0], ct);

        var (_, afterSplits, ignored) = await _sut.ScanPersonNameCleanupAsync(ct);
        Assert.Empty(afterSplits);
        Assert.Equal(1, ignored);
    }

    [Fact]
    public async Task AddCleanupIgnore_IsIdempotent()
    {
        var ct = TestContext.Current.CancellationToken;
        await SeedPersonAsync("by Alice.", ct);

        var (props, _, _) = await _sut.ScanPersonNameCleanupAsync(ct);
        await _sut.AddCleanupIgnoreAsync(props[0], ct);
        await _sut.AddCleanupIgnoreAsync(props[0], ct); // must not throw on the unique fingerprint index

        Assert.Single(await _sut.GetCleanupIgnoresAsync(ct));
    }

    [Fact]
    public async Task GetAndRemoveCleanupIgnore_RoundTripsAndResurfacesTheProposal()
    {
        var ct = TestContext.Current.CancellationToken;
        var personId = await SeedPersonAsync("by Alice.", ct);

        var (props, _, _) = await _sut.ScanPersonNameCleanupAsync(ct);
        await _sut.AddCleanupIgnoreAsync(props[0], ct);

        var row = Assert.Single(await _sut.GetCleanupIgnoresAsync(ct));
        Assert.Equal(personId, row.PersonId);
        Assert.Equal("by Alice.", row.PersonDisplayName);   // the current display name, joined from People
        Assert.Equal(CleanupIgnoreKind.Rename, row.Kind);
        Assert.Equal("by Alice.|Alice|Alice", row.ProposedContent);

        await _sut.RemoveCleanupIgnoreAsync(row.IgnoreId, ct);

        Assert.Empty(await _sut.GetCleanupIgnoresAsync(ct));
        Assert.Single((await _sut.ScanPersonNameCleanupAsync(ct)).Renames);
    }

    // -----------------------------------------------------------------------
    // Gap 3: ScanPersonNameCleanupAsync split detection
    // -----------------------------------------------------------------------

    [Fact]
    public async Task ScanPersonNameCleanupAsync_SlashSeparator_ReturnsSplitProposal()
    {
        var ct = TestContext.Current.CancellationToken;
        await SeedPersonAsync("Smith, John / Jones, Mary", ct);

        var (renames, splits, _) = await _sut.ScanPersonNameCleanupAsync(ct);

        Assert.Single(splits);
        Assert.Equal("Smith, John / Jones, Mary", splits[0].CurrentDisplayName);
        Assert.Equal(2, splits[0].Fragments.Count);
        Assert.Contains(splits[0].Fragments, f => f.ProposedDisplayName == "Smith, John");
        Assert.Contains(splits[0].Fragments, f => f.ProposedDisplayName == "Jones, Mary");
    }

    [Fact]
    public async Task ScanPersonNameCleanupAsync_SemicolonSeparator_ReturnsSplitProposal()
    {
        var ct = TestContext.Current.CancellationToken;
        await SeedPersonAsync("Alice; Bob", ct);

        var (_, splits, _) = await _sut.ScanPersonNameCleanupAsync(ct);

        Assert.Single(splits);
        Assert.Equal(2, splits[0].Fragments.Count);
        Assert.Contains(splits[0].Fragments, f => f.ProposedDisplayName == "Alice");
        Assert.Contains(splits[0].Fragments, f => f.ProposedDisplayName == "Bob");
    }

    [Fact]
    public async Task ScanPersonNameCleanupAsync_PipeSeparator_ReturnsSplitProposal()
    {
        var ct = TestContext.Current.CancellationToken;
        await SeedPersonAsync("Alice | Bob", ct);

        var (_, splits, _) = await _sut.ScanPersonNameCleanupAsync(ct);

        Assert.Single(splits);
        Assert.Equal(2, splits[0].Fragments.Count);
        Assert.Contains(splits[0].Fragments, f => f.ProposedDisplayName == "Alice");
        Assert.Contains(splits[0].Fragments, f => f.ProposedDisplayName == "Bob");
    }

    [Fact]
    public async Task ScanPersonNameCleanupAsync_SquishedPersonNotReturnedAsRename()
    {
        var ct = TestContext.Current.CancellationToken;
        await SeedPersonAsync("Smith, John / Jones, Mary", ct);

        var (renames, splits, _) = await _sut.ScanPersonNameCleanupAsync(ct);

        Assert.Empty(renames);
        Assert.Single(splits);
    }

    [Fact]
    public async Task ScanPersonNameCleanupAsync_FragmentsHaveCleanedNamesAndSortNames()
    {
        var ct = TestContext.Current.CancellationToken;
        await SeedPersonAsync("Smith, John / by Jones, Mary.", ct);

        var (_, splits, _) = await _sut.ScanPersonNameCleanupAsync(ct);

        Assert.Single(splits);
        var fragments = splits[0].Fragments;
        var jonesFragment = fragments.FirstOrDefault(f => f.ProposedDisplayName == "Jones, Mary");
        Assert.NotNull(jonesFragment);
        var smithFragment = fragments.FirstOrDefault(f => f.ProposedDisplayName == "Smith, John");
        Assert.NotNull(smithFragment);
        Assert.Equal("Smith, John", smithFragment!.SuggestedSortName);
    }

    // -----------------------------------------------------------------------
    // Gap 4: ApplySplitProposalAsync
    // -----------------------------------------------------------------------

    [Fact]
    public async Task ApplySplitProposalAsync_DeletesOriginalPersonAndCreatesNewPersons()
    {
        var ct = TestContext.Current.CancellationToken;
        var originalId = await SeedPersonAsync("Smith, John / Jones, Mary", ct);

        var proposal = new SplitProposal(
            originalId,
            "Smith, John / Jones, Mary",
            new[]
            {
                new SplitFragment("Smith, John", "Smith, John"),
                new SplitFragment("Jones, Mary", "Jones, Mary")
            });

        await _sut.ApplySplitProposalAsync([proposal], ct);

        await using var db = GetTrackingContext();
        var original = await db.People.FindAsync([originalId], ct);
        Assert.Null(original);

        var smithExists = await db.People.AnyAsync(p => p.DisplayName == "Smith, John", ct);
        var jonesExists = await db.People.AnyAsync(p => p.DisplayName == "Jones, Mary", ct);
        Assert.True(smithExists);
        Assert.True(jonesExists);
    }

    [Fact]
    public async Task ApplySplitProposalAsync_RepointsBookContributorsToNewPersons()
    {
        var ct = TestContext.Current.CancellationToken;
        var originalId = await SeedPersonAsync("Smith, John / Jones, Mary", ct);
        var roleId = await SeedContributorRoleAsync(ct);
        var bookId = await SeedBookAsync(ct, title: "Shared Book");
        await SeedBookContributorAsync(bookId, originalId, roleId, ct);

        var proposal = new SplitProposal(
            originalId,
            "Smith, John / Jones, Mary",
            new[]
            {
                new SplitFragment("Smith, John", "Smith, John"),
                new SplitFragment("Jones, Mary", "Jones, Mary")
            });

        await _sut.ApplySplitProposalAsync([proposal], ct);

        await using var db = GetTrackingContext();
        var originalContribs = await db.BookContributors.CountAsync(bc => bc.PersonId == originalId, ct);
        Assert.Equal(0, originalContribs);

        var smithId = (await db.People.FirstAsync(p => p.DisplayName == "Smith, John", ct)).PersonId;
        var jonesId = (await db.People.FirstAsync(p => p.DisplayName == "Jones, Mary", ct)).PersonId;

        var smithContrib = await db.BookContributors.CountAsync(bc => bc.PersonId == smithId && bc.BookId == bookId, ct);
        var jonesContrib = await db.BookContributors.CountAsync(bc => bc.PersonId == jonesId && bc.BookId == bookId, ct);
        Assert.Equal(1, smithContrib);
        Assert.Equal(1, jonesContrib);
    }

    [Fact]
    public async Task ApplySplitProposalAsync_FindsAnExistingPerson_HoweverTheNameWasComposed()
    {
        var ct = TestContext.Current.CancellationToken;
        var existingId = await SeedPersonAsync("\u00C5sa Larsson", ct);
        var originalId = await SeedPersonAsync("placeholder", ct);
        var bookId = await SeedBookAsync(ct, title: "Shared Book");
        await SeedBookContributorAsync(bookId, originalId, await SeedContributorRoleAsync(ct), ct);

        await _sut.ApplySplitProposalAsync(
            [new SplitProposal(originalId, "placeholder",
                [new SplitFragment("A\u030Asa Larsson", "Larsson, A\u030Asa"), new SplitFragment("Bo Ek", "Ek, Bo")])], ct);

        await using var db = GetTrackingContext();
        Assert.Equal(existingId, (await db.People.SingleAsync(p => p.DisplayName == "\u00C5sa Larsson", ct)).PersonId);
        Assert.True(await db.BookContributors.AnyAsync(bc => bc.BookId == bookId && bc.PersonId == existingId, ct));
    }

    [Fact]
    public async Task ApplySplitProposalAsync_APersonNamedTwice_IsCreditedOnce()
    {
        var ct = TestContext.Current.CancellationToken;
        var originalId = await SeedPersonAsync("Bo Ek / Bo Ek", ct);
        var roleId = await SeedContributorRoleAsync(ct);
        var bookId = await SeedBookAsync(ct, title: "Shared Book");
        await SeedBookContributorAsync(bookId, originalId, roleId, ct);
        var chapterId = await SeedChapterAsync(bookId, ct);
        await SeedChapterContributorAsync(chapterId, originalId, roleId, ct);

        await _sut.ApplySplitProposalAsync(
            [new SplitProposal(originalId, "Bo Ek / Bo Ek",
                [new SplitFragment("Bo Ek", "Ek, Bo"), new SplitFragment("Bo Ek", "Ek, Bo")])], ct);

        await using var db = GetTrackingContext();
        Assert.Equal(1, await db.BookContributors.CountAsync(bc => bc.BookId == bookId, ct));
        Assert.Equal(1, await db.BookChapterContributors.CountAsync(cc => cc.BookChapterId == chapterId, ct));
    }

    // -----------------------------------------------------------------------
    // UpdatePersonBioAsync tests
    // -----------------------------------------------------------------------

    [Fact]
    public async Task UpdatePersonBioAsync_PersistsAllSixFields()
    {
        var ct = TestContext.Current.CancellationToken;
        var personId = await SeedPersonAsync("Bio Author", ct);

        await _sut.UpdatePersonBioAsync(
            personId,
            bio: "A novelist.",
            birthDate: "1970-01-01",
            birthPlace: "London",
            deathDate: null,
            deathPlace: null,
            website: "https://example.com",
            ct);

        await using var db = GetTrackingContext();
        var person = await db.People.FindAsync([personId], ct);
        Assert.Equal("A novelist.", person!.Bio);
        Assert.Equal("1970-01-01", person.BirthDate);
        Assert.Equal("London", person.BirthPlace);
        Assert.Null(person.DeathDate);
        Assert.Null(person.DeathPlace);
        Assert.Equal("https://example.com", person.Website);
    }

    [Fact]
    public async Task UpdatePersonBioAsync_TrimsWhitespace()
    {
        var ct = TestContext.Current.CancellationToken;
        var personId = await SeedPersonAsync("Trim Author", ct);

        await _sut.UpdatePersonBioAsync(
            personId,
            bio: "  bio text  ",
            birthDate: " 1985 ",
            birthPlace: " Paris ",
            deathDate: null,
            deathPlace: null,
            website: " https://example.org ",
            ct);

        await using var db = GetTrackingContext();
        var person = await db.People.FindAsync([personId], ct);
        Assert.Equal("bio text", person!.Bio);
        Assert.Equal("1985", person.BirthDate);
        Assert.Equal("Paris", person.BirthPlace);
        Assert.Equal("https://example.org", person.Website);
    }

    [Fact]
    public async Task UpdatePersonBioAsync_UnknownPersonId_Throws()
    {
        var ct = TestContext.Current.CancellationToken;

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => _sut.UpdatePersonBioAsync(
                999999,
                bio: null, birthDate: null, birthPlace: null,
                deathDate: null, deathPlace: null, website: null,
                ct));
        Assert.Contains("999999", ex.Message);
    }

    // -----------------------------------------------------------------------
    // Category INamedLookup — entity interface compliance
    // -----------------------------------------------------------------------

    [Fact]
    public void Category_ImplementsINamedLookup()
    {
        var category = new Category { CategoryId = 42, Name = "Fiction" };

        // Category must implement INamedLookup
        var lookup = (BookDB.Models.Interfaces.INamedLookup)category;

        Assert.Equal(42, lookup.Id);
        Assert.Equal("Fiction", lookup.Name);
    }

    [Fact]
    public void PurchasePlace_ImplementsINamedLookup()
    {
        var place = new PurchasePlace { PurchasePlaceId = 7, Name = "Amazon" };

        // PurchasePlace must implement INamedLookup
        var lookup = (BookDB.Models.Interfaces.INamedLookup)place;

        Assert.Equal(7, lookup.Id);
        Assert.Equal("Amazon", lookup.Name);
    }

    // -----------------------------------------------------------------------
    // Category service methods
    // -----------------------------------------------------------------------

    private async Task<int> SeedCategoryAsync(string name, CancellationToken ct)
    {
        await using var db = GetTrackingContext();
        var cat = new Category { Name = name };
        db.Categories.Add(cat);
        await db.SaveChangesAsync(ct);
        return cat.CategoryId;
    }

    private async Task SeedBookCategoryAsync(int bookId, int categoryId, CancellationToken ct)
    {
        await using var db = GetTrackingContext();
        var bc = new BookCategory { BookId = bookId, CategoryId = categoryId };
        db.BookCategories.Add(bc);
        await db.SaveChangesAsync(ct);
    }

    private async Task<int> SeedPurchasePlaceAsync(string name, CancellationToken ct)
    {
        await using var db = GetTrackingContext();
        var place = new PurchasePlace { Name = name };
        db.PurchasePlaces.Add(place);
        await db.SaveChangesAsync(ct);
        return place.PurchasePlaceId;
    }

    [Fact]
    public async Task GetCategoryBookCountAsync_ReturnsCorrectCount()
    {
        var ct = TestContext.Current.CancellationToken;
        var catId = await SeedCategoryAsync("Fantasy", ct);
        var bookId1 = await SeedBookAsync(ct, title: "Book 1");
        var bookId2 = await SeedBookAsync(ct, title: "Book 2");
        await SeedBookCategoryAsync(bookId1, catId, ct);
        await SeedBookCategoryAsync(bookId2, catId, ct);

        var count = await _sut.GetCategoryBookCountAsync(catId, ct);

        Assert.Equal(2, count);
    }

    [Fact]
    public async Task GetCategoryBookCountAsync_UnusedCategory_ReturnsZero()
    {
        var ct = TestContext.Current.CancellationToken;
        var catId = await SeedCategoryAsync("Unused", ct);
        var count = await _sut.GetCategoryBookCountAsync(catId, ct);
        Assert.Equal(0, count);
    }

    [Fact]
    public async Task AddCategoryAsync_PersistsNewCategory()
    {
        var ct = TestContext.Current.CancellationToken;
        var newId = await _sut.AddCategoryAsync("TestCategory_Unique_28", ct);

        await using var db = GetTrackingContext();
        var cat = await db.Categories.FindAsync([newId], ct);
        Assert.NotNull(cat);
        Assert.Equal("TestCategory_Unique_28", cat!.Name);
    }

    [Fact]
    public async Task AddCategoryAsync_DuplicateName_Throws()
    {
        var ct = TestContext.Current.CancellationToken;
        await SeedCategoryAsync("Mystery", ct);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => _sut.AddCategoryAsync("Mystery", ct));
    }

    [Fact]
    public async Task AddCategoryAsync_DuplicateNameCaseInsensitive_Throws()
    {
        var ct = TestContext.Current.CancellationToken;
        await SeedCategoryAsync("Mystery", ct);
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => _sut.AddCategoryAsync("MYSTERY", ct));
    }

    [Fact]
    public async Task RenameCategoryAsync_UpdatesName()
    {
        var ct = TestContext.Current.CancellationToken;
        var catId = await SeedCategoryAsync("Old Category", ct);

        await _sut.RenameCategoryAsync(catId, "New Category", ct);

        await using var db = GetTrackingContext();
        var cat = await db.Categories.FindAsync([catId], ct);
        Assert.Equal("New Category", cat!.Name);
    }

    [Fact]
    public async Task DeleteCategoryAsync_WhenUnreferenced_RemovesRow()
    {
        var ct = TestContext.Current.CancellationToken;
        var catId = await SeedCategoryAsync("Unused Category", ct);

        await _sut.DeleteCategoryAsync(catId, ct);

        await using var db = GetTrackingContext();
        var cat = await db.Categories.FindAsync([catId], ct);
        Assert.Null(cat);
    }

    [Fact]
    public async Task DeleteCategoryAsync_WhenReferenced_Throws()
    {
        var ct = TestContext.Current.CancellationToken;
        var catId = await SeedCategoryAsync("Used Category", ct);
        var bookId = await SeedBookAsync(ct, title: "Some Book");
        await SeedBookCategoryAsync(bookId, catId, ct);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => _sut.DeleteCategoryAsync(catId, ct));
        Assert.Contains("Cannot delete Category", ex.Message);
    }

    // -----------------------------------------------------------------------
    // PurchasePlace service methods
    // -----------------------------------------------------------------------

    [Fact]
    public async Task GetPurchasePlaceBookCountAsync_ReturnsCorrectCount()
    {
        var ct = TestContext.Current.CancellationToken;
        var placeId = await SeedPurchasePlaceAsync("Amazon", ct);
        await SeedBookAsync(ct, title: "Bought Online");

        // Seed books with this purchase place
        await using var db = GetTrackingContext();
        var book1 = await db.Books.FirstAsync(b => b.Title == "Bought Online", ct);
        book1.PurchasePlaceId = placeId;
        await db.SaveChangesAsync(ct);

        var count = await _sut.GetPurchasePlaceBookCountAsync(placeId, ct);
        Assert.Equal(1, count);
    }

    [Fact]
    public async Task GetPurchasePlaceBookCountAsync_UnusedPlace_ReturnsZero()
    {
        var ct = TestContext.Current.CancellationToken;
        var placeId = await SeedPurchasePlaceAsync("Unused Place", ct);
        var count = await _sut.GetPurchasePlaceBookCountAsync(placeId, ct);
        Assert.Equal(0, count);
    }

    [Fact]
    public async Task AddPurchasePlaceAsync_PersistsNewPlace()
    {
        var ct = TestContext.Current.CancellationToken;
        var newId = await _sut.AddPurchasePlaceAsync("Local Bookshop", ct);

        await using var db = GetTrackingContext();
        var place = await db.PurchasePlaces.FindAsync([newId], ct);
        Assert.NotNull(place);
        Assert.Equal("Local Bookshop", place!.Name);
    }

    [Fact]
    public async Task RenamePurchasePlaceAsync_UpdatesName()
    {
        var ct = TestContext.Current.CancellationToken;
        var placeId = await SeedPurchasePlaceAsync("Old Place", ct);

        await _sut.RenamePurchasePlaceAsync(placeId, "New Place", ct);

        await using var db = GetTrackingContext();
        var place = await db.PurchasePlaces.FindAsync([placeId], ct);
        Assert.Equal("New Place", place!.Name);
    }

    [Fact]
    public async Task DeletePurchasePlaceAsync_WhenUnreferenced_RemovesRow()
    {
        var ct = TestContext.Current.CancellationToken;
        var placeId = await SeedPurchasePlaceAsync("Unused Place", ct);

        await _sut.DeletePurchasePlaceAsync(placeId, ct);

        await using var db = GetTrackingContext();
        var place = await db.PurchasePlaces.FindAsync([placeId], ct);
        Assert.Null(place);
    }

    [Fact]
    public async Task DeletePurchasePlaceAsync_WhenReferenced_Throws()
    {
        var ct = TestContext.Current.CancellationToken;
        var placeId = await SeedPurchasePlaceAsync("Used Place", ct);
        await using (var db = GetTrackingContext())
        {
            db.Books.Add(new Book { Title = "Ref Book", PurchasePlaceId = placeId });
            await db.SaveChangesAsync(ct);
        }
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => _sut.DeletePurchasePlaceAsync(placeId, ct));
        Assert.Contains("Cannot delete", ex.Message);
    }

    [Fact]
    public async Task MergePurchasePlacesAsync_RepointsAllBooksAndDeletesSource()
    {
        var ct = TestContext.Current.CancellationToken;
        var sourceId = await SeedPurchasePlaceAsync("Source Place", ct);
        var targetId = await SeedPurchasePlaceAsync("Target Place", ct);

        // Seed two books with sourceId
        await using (var db = GetTrackingContext())
        {
            db.Books.AddRange(
                new Book { Title = "Book A", PurchasePlaceId = sourceId },
                new Book { Title = "Book B", PurchasePlaceId = sourceId });
            await db.SaveChangesAsync(ct);
        }

        await _sut.MergePurchasePlacesAsync(sourceId, targetId, ct);

        await using var dbCheck = GetTrackingContext();
        var sourceExists = await dbCheck.PurchasePlaces.AnyAsync(p => p.PurchasePlaceId == sourceId, ct);
        var booksAtTarget = await dbCheck.Books.CountAsync(b => b.PurchasePlaceId == targetId, ct);
        Assert.False(sourceExists);
        Assert.Equal(2, booksAtTarget);
    }

    [Fact]
    public async Task MergePurchasePlacesAsync_SourceEqualsTarget_NoOp()
    {
        var ct = TestContext.Current.CancellationToken;
        var placeId = await SeedPurchasePlaceAsync("Same Place", ct);

        await _sut.MergePurchasePlacesAsync(placeId, placeId, ct);

        await using var db = GetTrackingContext();
        var place = await db.PurchasePlaces.FindAsync([placeId], ct);
        Assert.NotNull(place);
    }

    // -----------------------------------------------------------------------
    // Collections
    // -----------------------------------------------------------------------

    private async Task<int> SeedCollectionAsync(string name, int sortOrder, CancellationToken ct)
    {
        await using var db = GetTrackingContext();
        var c = new Collection { Name = name, SortOrder = sortOrder };
        db.Collections.Add(c);
        await db.SaveChangesAsync(ct);
        return c.CollectionId;
    }

    [Fact]
    public async Task AddCollectionAsync_AppendsWithNextSortOrder()
    {
        var ct = TestContext.Current.CancellationToken;
        await SeedCollectionAsync("Existing", 100, ct);

        var id = await _sut.AddCollectionAsync("New Collection", ct);

        await using var db = GetTrackingContext();
        var added = await db.Collections.FindAsync([id], ct);
        Assert.NotNull(added);
        Assert.Equal("New Collection", added!.Name);
        Assert.Equal(101, added.SortOrder);
    }

    [Fact]
    public async Task AddCollectionAsync_DuplicateName_Throws()
    {
        var ct = TestContext.Current.CancellationToken;
        await _sut.AddCollectionAsync("Duplicate", ct);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => _sut.AddCollectionAsync("duplicate", ct)); // case-insensitive
    }

    [Fact]
    public async Task RenameCollectionAsync_ChangesName()
    {
        var ct = TestContext.Current.CancellationToken;
        var id = await SeedCollectionAsync("Old", 0, ct);

        await _sut.RenameCollectionAsync(id, "Renamed", ct);

        await using var db = GetTrackingContext();
        var c = await db.Collections.FindAsync([id], ct);
        Assert.Equal("Renamed", c!.Name);
    }

    [Fact]
    public async Task GetCollectionBookCountAsync_CountsBooksInCollection()
    {
        var ct = TestContext.Current.CancellationToken;
        var id = await SeedCollectionAsync("WithBooks", 0, ct);
        await using (var db = GetTrackingContext())
        {
            db.Books.Add(new Book { Title = "B1", CollectionId = id });
            db.Books.Add(new Book { Title = "B2", CollectionId = id });
            await db.SaveChangesAsync(ct);
        }

        Assert.Equal(2, await _sut.GetCollectionBookCountAsync(id, ct));
    }

    [Fact]
    public async Task DeleteCollectionAsync_WhenEmpty_Removes()
    {
        var ct = TestContext.Current.CancellationToken;
        var id = await SeedCollectionAsync("Empty", 0, ct);

        await _sut.DeleteCollectionAsync(id, ct);

        await using var db = GetTrackingContext();
        Assert.Null(await db.Collections.FindAsync([id], ct));
    }

    [Fact]
    public async Task DeleteCollectionAsync_WhenHasBooks_Throws()
    {
        var ct = TestContext.Current.CancellationToken;
        var id = await SeedCollectionAsync("HasBooks", 0, ct);
        await using (var db = GetTrackingContext())
        {
            db.Books.Add(new Book { Title = "B", CollectionId = id });
            await db.SaveChangesAsync(ct);
        }

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => _sut.DeleteCollectionAsync(id, ct));
    }

    [Fact]
    public async Task ReorderCollectionsAsync_SetsSortOrderByPosition()
    {
        var ct = TestContext.Current.CancellationToken;
        var a = await SeedCollectionAsync("A", 0, ct);
        var b = await SeedCollectionAsync("B", 1, ct);
        var c = await SeedCollectionAsync("C", 2, ct);

        await _sut.ReorderCollectionsAsync(new[] { c, a, b }, ct);

        await using var db = GetTrackingContext();
        Assert.Equal(0, (await db.Collections.FindAsync([c], ct))!.SortOrder);
        Assert.Equal(1, (await db.Collections.FindAsync([a], ct))!.SortOrder);
        Assert.Equal(2, (await db.Collections.FindAsync([b], ct))!.SortOrder);
    }

    [Fact]
    public async Task MergeCollectionsAsync_MovesBooksToTargetAndDeletesSource()
    {
        var ct = TestContext.Current.CancellationToken;
        var source = await SeedCollectionAsync("Source", 0, ct);
        var target = await SeedCollectionAsync("Target", 1, ct);
        await using (var db = GetTrackingContext())
        {
            db.Books.Add(new Book { Title = "B1", CollectionId = source });
            db.Books.Add(new Book { Title = "B2", CollectionId = source });
            await db.SaveChangesAsync(ct);
        }

        await _sut.MergeCollectionsAsync(source, target, ct);

        await using var verify = GetTrackingContext();
        Assert.Null(await verify.Collections.FindAsync([source], ct));
        Assert.Equal(2, await verify.Books.CountAsync(b => b.CollectionId == target, ct));
    }
}
