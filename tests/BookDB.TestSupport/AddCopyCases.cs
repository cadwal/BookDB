using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using BookDB.Data.DbContexts;
using BookDB.Logic.Cataloguing;
using BookDB.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BookDB.TestSupport;

/// <summary>
/// *Add a copy*'s write, which every engine's class inherits: the book's copy count goes up by one and its edit time is
/// stamped, nothing else about it changes, and a book that is not there is an error. Each case names its book uniquely,
/// and gives it an ISBN of its own, so the engines that share one database across tests need no fresh library.
/// </summary>
public abstract class AddCopyCases
{
    /// <summary>Why the engine cannot run here, or null when it can.</summary>
    protected virtual string? SkipReason => null;

    /// <summary>A migrated library on the engine.</summary>
    protected abstract Task<IDbContextFactory<BookDbContext>> CreateFactoryAsync(CancellationToken cancellationToken);

    private static readonly DateTime LongAgo = new(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task<(IDbContextFactory<BookDbContext> Factory, Book Book)> SeedAsync()
    {
        Assert.SkipWhen(SkipReason is not null, SkipReason ?? string.Empty);
        var factory = await CreateFactoryAsync(Token);
        await using var db = await factory.CreateDbContextAsync(Token);
        var book = new Book
        {
            Title = "Add a copy " + Guid.NewGuid().ToString("N"),
            // The ISBN index is unique, and the shared databases keep every case's book.
            Isbn = "978" + Random.Shared.NextInt64(1_000_000_000, 10_000_000_000),
            Copies = 1,
        };
        db.Books.Add(book);
        await db.SaveChangesAsync(Token);
        // Saving stamps the edit time; set it back where the write under test can be seen to move it.
        await db.Books.Where(b => b.BookId == book.BookId)
            .ExecuteUpdateAsync(s => s.SetProperty(b => b.Updated, LongAgo), Token);
        return (factory, book);
    }

    [Fact]
    public async Task AddingACopy_CountsIt_AndChangesNothingElse()
    {
        var (factory, seeded) = await SeedAsync();

        await new BookMetadataService(factory).AddCopyAsync(seeded.BookId, Token);

        await using var db = await factory.CreateDbContextAsync(Token);
        var book = await db.Books.SingleAsync(b => b.BookId == seeded.BookId, Token);
        Assert.Equal(2, book.Copies);
        Assert.Equal(seeded.Title, book.Title);
        Assert.Equal(seeded.Isbn, book.Isbn);
        Assert.True(book.Updated > LongAgo);
        Assert.Equal(1, await db.Books.CountAsync(b => b.Title == seeded.Title, Token));
    }

    [Fact]
    public async Task EachCopy_AddsOneMore()
    {
        var (factory, seeded) = await SeedAsync();
        var service = new BookMetadataService(factory);

        await service.AddCopyAsync(seeded.BookId, Token);
        await service.AddCopyAsync(seeded.BookId, Token);

        await using var db = await factory.CreateDbContextAsync(Token);
        Assert.Equal(3, (await db.Books.SingleAsync(b => b.BookId == seeded.BookId, Token)).Copies);
    }

    private static async Task<BatchQueueItem> AddItemToReviewAsync(IDbContextFactory<BookDbContext> factory, string isbn)
    {
        await using var db = await factory.CreateDbContextAsync(Token);
        var item = new BatchQueueItem
        {
            Isbn = isbn, Status = BatchStatus.PendingReview, ResultJson = "{}", CreatedAt = LongAgo, UpdatedAt = LongAgo,
        };
        db.BatchQueueItems.Add(item);
        await db.SaveChangesAsync(Token);
        return item;
    }

    [Fact]
    public async Task ACopyForAReviewedItem_IsCountedOnce_AndSettlesTheItem()
    {
        var (factory, seeded) = await SeedAsync();
        var item = await AddItemToReviewAsync(factory, seeded.Isbn!);
        var service = new BookMetadataService(factory);

        await service.AddCopyForReviewedItemAsync(seeded.BookId, item.BatchQueueItemId, Token);
        await service.AddCopyForReviewedItemAsync(seeded.BookId, item.BatchQueueItemId, Token);

        await using var db = await factory.CreateDbContextAsync(Token);
        Assert.Equal(2, (await db.Books.SingleAsync(b => b.BookId == seeded.BookId, Token)).Copies);
        var settled = await db.BatchQueueItems.SingleAsync(i => i.BatchQueueItemId == item.BatchQueueItemId, Token);
        Assert.Equal(BatchStatus.Done, settled.Status);
        Assert.Null(settled.ResultJson);
    }

    [Fact]
    public async Task ACopyForAReviewedItem_OfABookThatIsNotThere_LeavesTheItemWaiting()
    {
        var (factory, seeded) = await SeedAsync();
        var item = await AddItemToReviewAsync(factory, seeded.Isbn!);

        await Assert.ThrowsAsync<InvalidOperationException>(() => new BookMetadataService(factory)
            .AddCopyForReviewedItemAsync(seeded.BookId + 1_000_000, item.BatchQueueItemId, Token));

        await using var db = await factory.CreateDbContextAsync(Token);
        var waiting = await db.BatchQueueItems.SingleAsync(i => i.BatchQueueItemId == item.BatchQueueItemId, Token);
        Assert.Equal(BatchStatus.PendingReview, waiting.Status);
    }

    [Fact]
    public async Task ABookThatIsNotThere_IsAnError()
    {
        var (factory, seeded) = await SeedAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => new BookMetadataService(factory).AddCopyAsync(seeded.BookId + 1_000_000, Token));
    }
}
