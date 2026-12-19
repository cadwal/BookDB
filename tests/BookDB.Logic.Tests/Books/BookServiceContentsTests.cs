using BookDB.Data.Sqlite;
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using BookDB.Data.DbContexts;
using BookDB.Logic.Books;
using BookDB.Models.Entities;
using DbUp;
using Microsoft.EntityFrameworkCore;
using Xunit;
using BookDB.TestSupport;

namespace BookDB.Logic.Tests.Books;

/// <summary>
/// The book's contents for the Full Details window: volumes and chapters by number whatever order they were written
/// in, a chapter's people in the order they were added, and nothing of another book's.
/// </summary>
public sealed class BookServiceContentsTests : IDisposable
{
    private readonly string _dbPath;
    private readonly TestBookDbContextFactory _factory;
    private readonly BookService _sut;

    public BookServiceContentsTests()
    {
        _dbPath = Path.Combine(TestTemp.Root, $"bookdb_contents_test_{Guid.NewGuid():N}.db");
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
        _sut = new BookService(_factory);
    }

    public void Dispose() => SqliteTestDatabase.Delete(_dbPath);

    [Fact]
    public async Task GetBookContents_OrdersVolumesAndChaptersByNumber_AndPeopleAsAdded()
    {
        var ct = TestContext.Current.CancellationToken;
        int bookId;
        await using (var db = await _factory.CreateDbContextAsync(ct))
        {
            var roles = await db.ContributorRoles.ToDictionaryAsync(role => role.Code, role => role.ContributorRoleId, ct);
            var book = new Book { Title = "Collected" };
            var other = new Book { Title = "Another" };
            db.Books.AddRange(book, other);
            var zelda = new Person { DisplayName = "Zelda Ström", SortName = "Ström, Zelda" };
            var anna = new Person { DisplayName = "Anna Berg", SortName = "Berg, Anna" };
            db.People.AddRange(zelda, anna);
            await db.SaveChangesAsync(ct);
            bookId = book.BookId;

            var second = new BookVolume { BookId = bookId, VolumeNumber = 2 };
            second.Chapters.Add(new BookChapter { ChapterNumber = 3, Title = "Third" });
            var first = new BookChapter { ChapterNumber = 1, Title = "First" };
            first.Contributors.Add(new BookChapterContributor { PersonId = zelda.PersonId, ContributorRoleId = roles["Translator"] });
            first.Contributors.Add(new BookChapterContributor { PersonId = anna.PersonId, ContributorRoleId = roles["Author"] });
            second.Chapters.Add(first);
            var firstVolume = new BookVolume { BookId = bookId, VolumeNumber = 1, Title = "Opening" };
            db.BookVolumes.AddRange(second, firstVolume, new BookVolume { BookId = other.BookId, VolumeNumber = 1 });
            await db.SaveChangesAsync(ct);
        }

        var volumes = await _sut.GetBookContentsAsync(bookId, ct);

        Assert.Equal([1, 2], volumes.Select(volume => volume.VolumeNumber));
        Assert.Equal("Opening", volumes[0].Title);
        Assert.Empty(volumes[0].Chapters);
        Assert.Equal(["First", "Third"], volumes[1].Chapters.Select(chapter => chapter.Title));
        Assert.Equal(
            [("Zelda Ström", "Translator"), ("Anna Berg", "Author")],
            volumes[1].Chapters.First().Contributors.Select(link => (link.Person!.DisplayName, link.ContributorRole!.Code)));
    }
}
