using System.Linq;
using System.Threading.Tasks;
using BookDB.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BookDB.Data.Tests;

/// <summary>
/// The context composes text (NFC) on every save, so each path that writes through it stores one form of "å".
/// </summary>
public sealed class BookDbContextComposedTextTests(SqliteTestDbFixture fixture) : IClassFixture<SqliteTestDbFixture>
{
    private const string Composed = "Från";
    private const string Decomposed = "Från";

    private readonly SqliteTestDbFixture _fixture = fixture;

    [Fact]
    public async Task SaveChanges_ComposesTheTextOfAnAddedRow()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        int bookId;
        await using (var db = _fixture.CreateContext())
        {
            var book = new Book { Title = Decomposed, Subtitle = Decomposed + " och tillbaka" };
            db.Books.Add(book);
            await db.SaveChangesAsync(cancellationToken);
            bookId = book.BookId;
        }

        await using var verify = _fixture.CreateContext();
        var stored = await verify.Books.AsNoTracking().SingleAsync(b => b.BookId == bookId, cancellationToken);
        Assert.Equal(Composed, stored.Title);
        Assert.Equal(Composed + " och tillbaka", stored.Subtitle);
    }

    [Fact]
    public void SaveChanges_Synchronous_ComposesTheTextOfAnAddedRow()
    {
        int publisherId;
        using (var db = _fixture.CreateContext())
        {
            var publisher = new Publisher { Name = Decomposed + " synkront" };
            db.Publishers.Add(publisher);
            db.SaveChanges();
            publisherId = publisher.PublisherId;
        }

        using var verify = _fixture.CreateContext();
        Assert.Equal(Composed + " synkront", verify.Publishers.Single(p => p.PublisherId == publisherId).Name);
    }

    [Fact]
    public async Task SaveChanges_ComposesEveryTextColumnOfAModifiedRow_NotOnlyTheChangedOne()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        int bookId;
        await using (var db = _fixture.CreateContext())
        {
            var book = new Book { Title = "Placeholder" };
            db.Books.Add(book);
            await db.SaveChangesAsync(cancellationToken);
            bookId = book.BookId;
            // A row written before text was composed: ExecuteUpdate bypasses SaveChanges.
            await db.Books.Where(b => b.BookId == bookId)
                .ExecuteUpdateAsync(s => s.SetProperty(b => b.Title, Decomposed), cancellationToken);
        }

        await using (var db = _fixture.CreateContext())
        {
            var book = await db.Books.AsTracking().SingleAsync(b => b.BookId == bookId, cancellationToken);
            Assert.Equal(Decomposed, book.Title);
            book.Comments = "edited";
            await db.SaveChangesAsync(cancellationToken);
        }

        await using var verify = _fixture.CreateContext();
        var stored = await verify.Books.AsNoTracking().SingleAsync(b => b.BookId == bookId, cancellationToken);
        Assert.Equal(Composed, stored.Title);
        Assert.Equal("edited", stored.Comments);
    }
}
