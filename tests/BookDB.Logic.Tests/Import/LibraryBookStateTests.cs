using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using BookDB.Data;
using BookDB.Data.Sqlite;
using BookDB.Logic.Import;
using BookDB.Models.Entities;
using BookDB.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace BookDB.Logic.Tests.Import;

public sealed class LibraryBookStateTests : IAsyncLifetime
{
    private readonly string _databasePath = TestTemp.NewPath(".db");
    private TestBookDbContextFactory _factory = null!;

    public async ValueTask InitializeAsync()
    {
        var connectionString = $"Data Source={_databasePath}";
        await new SqliteDbUpRunner(connectionString, NullLogger<DatabaseStartupService>.Instance, TestTemp.NewPath(".upgrade-copies"))
            .RunAsync(new Progress<(int applied, int total)>(), CancellationToken.None);
        _factory = new TestBookDbContextFactory(
            new DbContextOptionsBuilder<BookDB.Data.DbContexts.BookDbContext>().UseBookDbSqlite(connectionString).Options);
    }

    public ValueTask DisposeAsync()
    {
        SqliteTestDatabase.Delete(_databasePath);
        return ValueTask.CompletedTask;
    }

    /// <summary>A re-import matches every book of the library: more ids than SQLite takes as parameters in one query.</summary>
    [Fact]
    public async Task MoreBooksThanOneQueryTakes_AreAllRead()
    {
        int plainId, coveredId;
        await using (var dbContext = _factory.CreateDbContext())
        {
            var plain = new Book { Title = "Plain" };
            var covered = new Book { Title = "Covered" };
            dbContext.Books.AddRange(plain, covered);
            await dbContext.SaveChangesAsync(TestContext.Current.CancellationToken);
            dbContext.BookImages.Add(new BookImage
            {
                BookId = covered.BookId, ImageData = [0xFF, 0xD8, 0xFF], MimeType = "image/jpeg", IsPrimary = true,
                BookImageTypeId = ImportImageTypes.Cover, Added = DateTime.UtcNow,
            });
            await dbContext.SaveChangesAsync(TestContext.Current.CancellationToken);
            (plainId, coveredId) = (plain.BookId, covered.BookId);
        }
        var otherIds = Enumerable.Range(1, 40_000).Select(i => i + coveredId + plainId);
        var bookIds = otherIds.Prepend(plainId).Append(coveredId).ToList();

        await using var reader = _factory.CreateDbContext();
        var states = await LibraryBookState.LoadAsync(reader, bookIds, TestContext.Current.CancellationToken);

        Assert.Equal([plainId, coveredId], states.Keys.Order().ToArray());
        Assert.False(states[plainId].HasCover);
        Assert.True(states[coveredId].HasCover);
        Assert.True(states[coveredId].HasPrimaryImage);
    }
}
