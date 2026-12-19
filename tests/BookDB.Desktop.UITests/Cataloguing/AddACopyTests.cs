using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using BookDB.Data.DbContexts;
using BookDB.Desktop.Cataloguing;
using BookDB.Desktop.Messages;
using BookDB.Desktop.UITests.Harness;
using BookDB.Desktop.Windows;
using BookDB.Logic.Cataloguing;
using BookDB.MetadataSources.Services;
using BookDB.Models.Entities;
using BookDB.Models.Metadata;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace BookDB.Desktop.UITests.Cataloguing;

/// <summary>
/// *Add a copy* at the duplicate-ISBN dialog, in each of the three places it appears (the guided add, the batch review
/// and the merge review): the known book's copy count goes up by one, no lookup runs, no book is added, and the list is
/// told the book changed. Each host has its own messenger, so another test's messages are not counted.
/// </summary>
public class AddACopyTests : HeadlessTest
{
    private const string Isbn = "9780451526538";

    private static BookMetadata MakeSource(string sourceName, string title = "Looked-up 1984") =>
        new(Title: title, Subtitle: null, Authors: ["George Orwell"], Publisher: null, PubDate: null,
            Language: null, Isbn: Isbn, Pages: null, Description: null,
            CoverImageUrl: null, Series: null, SeriesNumber: null, SourceName: sourceName);

    private sealed class CountingLookupService : IMetadataLookupService
    {
        public int Calls;

        public Task<MetadataLookupResult> FetchAllSourcesAsync(string isbn, CancellationToken ct = default)
        {
            Calls++;
            return Task.FromResult(new MetadataLookupResult([MakeSource("GoogleBooks")], 1, 0));
        }
    }

    /// <summary>The books the list is told were saved; the messenger holds this weakly, so the test keeps it.</summary>
    private sealed class SavedBooks
    {
        public List<int> BookIds { get; } = [];

        public static SavedBooks ListenOn(IMessenger messenger)
        {
            var saved = new SavedBooks();
            messenger.Register<SavedBooks, BookSavedMessage>(saved, (recipient, message) => recipient.BookIds.Add(message.Value));
            return saved;
        }
    }

    private static IWindowService ChoosingAddCopy(bool editorsClose = true)
    {
        var windowService = Substitute.For<IWindowService>();
        windowService.CloseBookEditorsAsync().Returns(editorsClose);
        windowService.ShowDuplicateIsbnDialogAsync(Arg.Any<string>(), Arg.Any<string>())
            .Returns(Task.FromResult(DuplicateIsbnResult.AddCopy));
        return windowService;
    }

    /// <summary>
    /// A scan of a new ISBN form that the lookup mapped onto the book already in the library; two sources that
    /// disagree, as an agreeing one is accepted before any dialog.
    /// </summary>
    private static async Task<BatchQueueItem> AddItemToReviewAsync(
        BatchQueueService queue, int existingBookId, CancellationToken cancellationToken)
    {
        var item = await queue.EnqueueAsync(Isbn, bookId: null, ct: cancellationToken);
        var payload = new BatchReviewPayload(
            [MakeSource("GoogleBooks"), MakeSource("OpenLibrary", "Nineteen Eighty-Four")], existingBookId, WasNewIsbn: true);
        await queue.UpdateStatusAsync(
            item.BatchQueueItemId, BatchStatus.PendingReview, JsonSerializer.Serialize(payload), ct: cancellationToken);
        return (await queue.GetItemAsync(item.BatchQueueItemId, cancellationToken))!;
    }

    private static Task AssertOneBookWithTwoCopiesAsync(TestHost host, CancellationToken cancellationToken) =>
        AssertOneBookAsync(host, copies: 2, cancellationToken);

    private static async Task AssertOneBookAsync(TestHost host, int copies, CancellationToken cancellationToken)
    {
        var factory = host.Resolve<IDbContextFactory<BookDbContext>>();
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        var book = await db.Books.SingleAsync(cancellationToken);
        Assert.Equal(copies, book.Copies);
        Assert.Equal("Existing 1984", book.Title);
    }

    [Fact]
    public async Task TheGuidedAdd_CountsTheCopy_WithNoLookup()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        await RunUi(async () =>
        {
            var windowService = ChoosingAddCopy();
            var lookup = new CountingLookupService();
            using var host = TestHost.Create(s =>
            {
                s.AddSingleton<IMetadataLookupService>(lookup);
                s.AddSingleton(windowService);
                s.AddSingleton<IMessenger>(new WeakReferenceMessenger());
            });
            var existing = await SeedData.AddBookAsync(host, "Existing 1984", Isbn, cancellationToken);
            var saved = SavedBooks.ListenOn(host.Resolve<IMessenger>());

            var vm = host.Resolve<AddBookIdentifyViewModel>();
            vm.Initialize(null);
            var closedWith = new List<bool?>();
            vm.CloseDialog = r => closedWith.Add(r);
            vm.IsbnText = Isbn;
            await vm.LookUpCommand.ExecuteAsync(null);

            Assert.Equal(new bool?[] { true }, closedWith);
            Assert.Equal(0, lookup.Calls);
            Assert.Equal([existing.BookId], saved.BookIds);
            await AssertOneBookWithTwoCopiesAsync(host, cancellationToken);

            var factory = host.Resolve<IDbContextFactory<BookDbContext>>();
            await using var db = await factory.CreateDbContextAsync(cancellationToken);
            Assert.Equal(0, await db.BatchQueueItems.CountAsync(cancellationToken));
        });
    }

    [Fact]
    public async Task TheBatchReview_CountsTheCopy_AndOpensNoReview()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        await RunUi(async () =>
        {
            var windowService = ChoosingAddCopy();
            using var host = TestHost.Create(s =>
            {
                s.AddSingleton(windowService);
                s.AddSingleton<IMessenger>(new WeakReferenceMessenger());
            });
            var existing = await SeedData.AddBookAsync(host, "Existing 1984", Isbn, cancellationToken);
            var saved = SavedBooks.ListenOn(host.Resolve<IMessenger>());

            var queue = host.Resolve<BatchQueueService>();
            var item = await AddItemToReviewAsync(queue, existing.BookId, cancellationToken);

            var outcome = await host.Resolve<IBatchReviewRunner>().ReviewItemAsync(item);

            Assert.Equal(BatchReviewOutcome.Saved, outcome);
            await windowService.Received(1).ShowDuplicateIsbnDialogAsync(Isbn, "Existing 1984");
            await windowService.DidNotReceiveWithAnyArgs().ShowMergeReviewDialogAsync(
                default!, default, default!, default, default, default, default, default, default, default);
            Assert.Equal([existing.BookId], saved.BookIds);
            Assert.Equal(BatchStatus.Done, (await queue.GetItemAsync(item.BatchQueueItemId, cancellationToken))!.Status);
            await AssertOneBookWithTwoCopiesAsync(host, cancellationToken);
        });
    }

    [Fact]
    public async Task TheMergeReview_CountsTheCopy_AndAddsNoBook()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        await RunUi(async () =>
        {
            var windowService = ChoosingAddCopy();
            using var host = TestHost.Create(s =>
            {
                s.AddSingleton(windowService);
                s.AddSingleton<IMessenger>(new WeakReferenceMessenger());
            });
            var existing = await SeedData.AddBookAsync(host, "Existing 1984", Isbn, cancellationToken);
            var saved = SavedBooks.ListenOn(host.Resolve<IMessenger>());

            bool? closedWith = null;
            var vm = MakeMergeReview(host, windowService, r => closedWith = r);
            await vm.InitializeAsync();

            await vm.SaveCommand.ExecuteAsync(null);

            Assert.True(closedWith);
            await windowService.Received(1).ShowDuplicateIsbnDialogAsync(Isbn, "Existing 1984");
            Assert.Equal([existing.BookId], saved.BookIds);
            await AssertOneBookWithTwoCopiesAsync(host, cancellationToken);
        });
    }

    private static TestHost CreateHost(IWindowService windowService) => TestHost.Create(s =>
    {
        s.AddSingleton(windowService);
        s.AddSingleton<IMessenger>(new WeakReferenceMessenger());
    });

    private static MergeReviewViewModel MakeMergeReview(
        TestHost host, IWindowService windowService, System.Action<bool?> close, int? batchQueueItemId = null) => new(
        sources: [MakeSource("GoogleBooks")],
        currentBook: null,
        coverOptions: [],
        bookMetadataService: host.Resolve<IBookMetadataService>(),
        messenger: host.Resolve<IMessenger>(),
        existingBookId: null,
        collectionId: null,
        closeDialog: close,
        windowService: windowService,
        bookService: host.Resolve<BookDB.Logic.Books.IBookService>(),
        lookupService: host.Resolve<BookDB.Logic.Lookups.ILookupService>(),
        batchQueueItemId: batchQueueItemId);

    private static async Task<BatchQueueItem> QueueItemInReviewAsync(BatchQueueService queue, CancellationToken cancellationToken)
    {
        var item = await queue.EnqueueAsync(Isbn, bookId: null, ct: cancellationToken);
        await queue.UpdateStatusAsync(item.BatchQueueItemId, BatchStatus.PendingReview, "[]", ct: cancellationToken);
        return item;
    }

    private static async Task RefuseDoneAsync(TestHost host, CancellationToken cancellationToken)
    {
        await using var db = await host.Resolve<IDbContextFactory<BookDbContext>>().CreateDbContextAsync(cancellationToken);
        await db.Database.ExecuteSqlRawAsync(
            "CREATE TRIGGER RefuseDone BEFORE UPDATE ON BatchQueueItem WHEN NEW.Status = 'Done' "
            + "BEGIN SELECT RAISE(ABORT, 'refused'); END", cancellationToken);
    }

    [Fact]
    public async Task TheMergeReviewOfAQueueItem_CountsTheCopy_AndSettlesTheItem()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        await RunUi(async () =>
        {
            var windowService = ChoosingAddCopy();
            using var host = CreateHost(windowService);
            await SeedData.AddBookAsync(host, "Existing 1984", Isbn, cancellationToken);
            var queue = host.Resolve<BatchQueueService>();
            var item = await QueueItemInReviewAsync(queue, cancellationToken);
            bool? closedWith = null;

            var vm = MakeMergeReview(host, windowService, r => closedWith = r, item.BatchQueueItemId);
            await vm.InitializeAsync();
            await vm.SaveCommand.ExecuteAsync(null);

            Assert.True(closedWith);
            await AssertOneBookWithTwoCopiesAsync(host, cancellationToken);
            Assert.Equal(BatchStatus.Done, (await queue.GetItemAsync(item.BatchQueueItemId, cancellationToken))!.Status);
        });
    }

    /// <summary>The copy and the item's *done* are one write, so an item left in review has added no copy.</summary>
    [Fact]
    public async Task TheMergeReviewOfAQueueItem_WhenTheItemCannotBeMarkedDone_AddsNoCopy()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        await RunUi(async () =>
        {
            var windowService = ChoosingAddCopy();
            using var host = CreateHost(windowService);
            await SeedData.AddBookAsync(host, "Existing 1984", Isbn, cancellationToken);
            var item = await QueueItemInReviewAsync(host.Resolve<BatchQueueService>(), cancellationToken);
            await RefuseDoneAsync(host, cancellationToken);
            bool? closedWith = null;

            var vm = MakeMergeReview(host, windowService, r => closedWith = r, item.BatchQueueItemId);
            await vm.InitializeAsync();
            await vm.SaveCommand.ExecuteAsync(null);

            Assert.False(closedWith);
            await AssertOneBookAsync(host, copies: 1, cancellationToken);
        });
    }

    /// <summary>An editor left open on the book would write its old values back over the update.</summary>
    [Fact]
    public async Task UpdatingTheExistingBook_WithItsEditKept_WritesNothing()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        await RunUi(async () =>
        {
            var windowService = Substitute.For<IWindowService>();
            windowService.CloseBookEditorsAsync().Returns(false);
            windowService.ShowDuplicateIsbnDialogAsync(Arg.Any<string>(), Arg.Any<string>())
                .Returns(Task.FromResult(DuplicateIsbnResult.UpdateExisting));
            using var host = CreateHost(windowService);
            await SeedData.AddBookAsync(host, "Existing 1984", Isbn, cancellationToken);
            bool? closedWith = null;

            var vm = MakeMergeReview(host, windowService, r => closedWith = r);
            await vm.InitializeAsync();
            await vm.SaveCommand.ExecuteAsync(null);

            Assert.Null(closedWith);
            await AssertOneBookAsync(host, copies: 1, cancellationToken);
        });
    }

    /// <summary>An editor left open on the book would write its old copy count back, so keeping it open adds no copy.</summary>
    [Fact]
    public async Task KeepingAnEditedBookOpen_AddsNoCopy_InAnyOfTheThree()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        await RunUi(async () =>
        {
            var windowService = ChoosingAddCopy(editorsClose: false);
            using var host = CreateHost(windowService);
            var existing = await SeedData.AddBookAsync(host, "Existing 1984", Isbn, cancellationToken);
            var closedWith = new List<bool?>();

            var guidedAdd = host.Resolve<AddBookIdentifyViewModel>();
            guidedAdd.Initialize(null);
            guidedAdd.CloseDialog = closedWith.Add;
            guidedAdd.IsbnText = Isbn;
            await guidedAdd.LookUpCommand.ExecuteAsync(null);

            var queue = host.Resolve<BatchQueueService>();
            var item = await AddItemToReviewAsync(queue, existing.BookId, cancellationToken);
            await host.Resolve<IBatchReviewRunner>().ReviewItemAsync(item);

            var mergeReview = MakeMergeReview(host, windowService, closedWith.Add);
            await mergeReview.InitializeAsync();
            await mergeReview.SaveCommand.ExecuteAsync(null);

            await AssertOneBookAsync(host, copies: 1, cancellationToken);
            Assert.Empty(closedWith);
            Assert.Equal(BatchStatus.PendingReview, (await queue.GetItemAsync(item.BatchQueueItemId, cancellationToken))!.Status);
        });
    }

    [Fact]
    public async Task TheBatchReview_WhenTheItemCannotBeMarkedDone_AddsNoCopy()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        await RunUi(async () =>
        {
            using var host = CreateHost(ChoosingAddCopy());
            var existing = await SeedData.AddBookAsync(host, "Existing 1984", Isbn, cancellationToken);
            var item = await AddItemToReviewAsync(host.Resolve<BatchQueueService>(), existing.BookId, cancellationToken);
            await RefuseDoneAsync(host, cancellationToken);

            await Assert.ThrowsAnyAsync<System.Exception>(() => host.Resolve<IBatchReviewRunner>().ReviewItemAsync(item));

            await AssertOneBookAsync(host, copies: 1, cancellationToken);
        });
    }

    [Fact]
    public async Task TheBatchReview_OfABookDeletedSince_ReviewsItAsANewOne()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        await RunUi(async () =>
        {
            var windowService = ChoosingAddCopy();
            using var host = CreateHost(windowService);
            var existing = await SeedData.AddBookAsync(host, "Existing 1984", Isbn, cancellationToken);
            var item = await AddItemToReviewAsync(host.Resolve<BatchQueueService>(), existing.BookId, cancellationToken);
            await host.Resolve<BookDB.Logic.Books.IBookService>().DeleteBooksAsync([existing.BookId], cancellationToken);

            await host.Resolve<IBatchReviewRunner>().ReviewItemAsync(item);

            await windowService.DidNotReceiveWithAnyArgs().ShowDuplicateIsbnDialogAsync(default!, default!);
            await windowService.Received(1).ShowMergeReviewDialogAsync(
                Arg.Any<IReadOnlyList<BookMetadata>>(), Arg.Is<BookMetadata?>(book => book == null),
                Arg.Any<IReadOnlyList<CoverOption>>(), Arg.Is<int?>(bookId => bookId == null), Arg.Any<int?>(),
                Arg.Any<IReadOnlyList<string>?>(), Arg.Any<IReadOnlyList<string>?>(), Arg.Any<IReadOnlyList<string>?>(),
                Arg.Any<Avalonia.Controls.Window?>(), Arg.Any<int?>());
        });
    }
}
