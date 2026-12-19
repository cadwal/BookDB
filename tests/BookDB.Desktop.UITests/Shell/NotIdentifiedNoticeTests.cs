using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using System.Threading.Tasks;
using BookDB.Desktop.Books;
using BookDB.Desktop.Cataloguing;
using BookDB.Desktop.Localization;
using BookDB.Desktop.Shell;
using BookDB.Desktop.UITests.Harness;
using BookDB.Desktop.Windows;
using BookDB.Logic.Books;
using BookDB.Logic.Cataloguing;
using BookDB.Models.Entities;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BookDB.Desktop.UITests.Shell;

/// <summary>
/// A run started from the phone that leaves books no source could identify says so in the status bar, and
/// only there: the user is likely at the shelf, so nothing takes focus, and a batch window already open lists
/// the failures itself.
/// </summary>
public class NotIdentifiedNoticeTests : HeadlessTest
{
    private const string Isbn = "9789127106178";

    private sealed record Scene(TestHost Host, MainWindow Main, MainWindowViewModel ViewModel, int ItemId, int BookId);

    /// <summary>Each test its own messenger: they send progress messages, which would reach other tests' windows.</summary>
    private static TestHost NewHost(Action<IServiceCollection>? configure = null) =>
        TestHost.Create(services =>
        {
            services.AddSingleton<IMessenger>(new WeakReferenceMessenger());
            configure?.Invoke(services);
        });

    /// <summary>The phone saved the book under its ISBN, and the run could not identify it.</summary>
    private static async Task<Scene> ArrangeAsync(TestHost host)
    {
        var (itemId, bookId) = await AddNotIdentifiedAsync(host, Isbn);

        var main = host.Resolve<MainWindow>();
        var viewModel = (MainWindowViewModel)main.DataContext!;
        await viewModel.InitializeAsync();
        main.Show();
        Ui.Pump();
        return new Scene(host, main, viewModel, itemId, bookId);
    }

    private static async Task<(int ItemId, int BookId)> AddNotIdentifiedAsync(TestHost host, string isbn)
    {
        var ct = TestContext.Current.CancellationToken;
        var book = await host.Resolve<IBookService>()
            .AddBookWithContributorsAsync(new Book { Title = isbn, Isbn = isbn }, [], ct);
        var queue = host.Resolve<BatchQueueService>();
        var item = await queue.EnqueueAsync(isbn, book.BookId, ct: ct);
        await queue.UpdateStatusAsync(
            item.BatchQueueItemId, BatchStatus.Failed, null, BatchFailureReason.NoResults.ToString(), ct);
        return (item.BatchQueueItemId, book.BookId);
    }

    private static void EndRun(Scene scene) => Run(scene, scene.ItemId);

    /// <summary>One run from start to end, as the processor reports it, failing the given items.</summary>
    private static void Run(Scene scene, params int[] failedItemIds)
    {
        var messenger = scene.Host.Resolve<IMessenger>();
        messenger.Send(new BatchQueueProgressMessage { Current = 0, Total = 1, IsRunning = true });
        Ui.Pump();
        messenger.Send(new BatchQueueProgressMessage
        {
            Current = 1,
            Total = 1,
            IsRunning = false,
            FailedCount = failedItemIds.Length,
            FailedItemIds = failedItemIds,
        });
        Ui.Pump();
    }

    private static string NoticeText(int count) =>
        string.Format(CountedText.Pick(count, Resources.StatusBar_NotIdentified_One, Resources.StatusBar_NotIdentified_Other), count);

    private static void Close(Scene scene)
    {
        scene.Host.Resolve<IWindowService>().CloseAllSecondaryWindows();
        scene.Main.Close();
    }

    [Fact]
    public async Task ARunThatEndsWithBooksNotIdentified_AndNoWindowWatching_SaysSoWithoutTakingFocus()
    {
        await RunUi(async () =>
        {
            using var host = NewHost();
            var scene = await ArrangeAsync(host);
            var focusedBefore = scene.Main.FocusManager?.GetFocusedElement();

            EndRun(scene);

            Assert.True(scene.ViewModel.ShowNotIdentifiedNotice);
            Assert.Equal(NoticeText(1), scene.ViewModel.NotIdentifiedText);
            Assert.True(scene.Main.ButtonFor(scene.ViewModel.ShowNotIdentifiedCommand).IsEffectivelyVisible);
            Assert.Empty(scene.Main.OwnedWindows);
            Assert.Same(focusedBefore, scene.Main.FocusManager?.GetFocusedElement());

            Close(scene);
        });
    }

    [Fact]
    public async Task WithTheBatchWindowOpen_TheNoticeStaysQuiet()
    {
        await RunUi(async () =>
        {
            using var host = NewHost();
            var scene = await ArrangeAsync(host);
            host.Resolve<IWindowService>().OpenBatchQueueWindow();
            Ui.Pump();

            EndRun(scene);

            Assert.False(scene.ViewModel.ShowNotIdentifiedNotice);

            Close(scene);
        });
    }

    [Fact]
    public async Task TwoRunsThatDoNotOverlap_TheNoticeHoldsTheBooksOfBoth_UntilItIsOpened()
    {
        await RunUi(async () =>
        {
            const string secondIsbn = "9780140449136";
            using var host = NewHost();
            var scene = await ArrangeAsync(host);
            var (secondItemId, _) = await AddNotIdentifiedAsync(host, secondIsbn);

            EndRun(scene);
            Run(scene, secondItemId);

            Assert.Equal(NoticeText(2), scene.ViewModel.NotIdentifiedText);

            await scene.Main.ButtonFor(scene.ViewModel.ShowNotIdentifiedCommand).ClickAsync();

            var window = Assert.Single(scene.Main.OwnedWindows.OfType<NotIdentifiedWindow>());
            var list = (NotIdentifiedWindowViewModel)window.DataContext!;
            Assert.Equal(new[] { Isbn, secondIsbn }.Order(), list.Books.Select(book => book.Isbn).Order());
            Assert.False(scene.ViewModel.ShowNotIdentifiedNotice);

            Run(scene, secondItemId);

            Assert.Equal(NoticeText(1), scene.ViewModel.NotIdentifiedText);

            Close(scene);
        });
    }

    [Fact]
    public async Task AWindowThatCannotBeOpened_LeavesTheNotice()
    {
        await RunUi(async () =>
        {
            using var host = NewHost(services => services.AddTransient<NotIdentifiedWindowViewModel>(
                _ => throw new InvalidOperationException("the list could not be read")));
            var scene = await ArrangeAsync(host);
            EndRun(scene);

            await Assert.ThrowsAsync<InvalidOperationException>(() => scene.ViewModel.ShowNotIdentifiedCommand.ExecuteAsync(null));

            Assert.Equal(NoticeText(1), scene.ViewModel.NotIdentifiedText);

            Close(scene);
        });
    }

    [Fact]
    public async Task ALaterRunWithNothingNotIdentified_LeavesTheNoticeAsItWas()
    {
        await RunUi(async () =>
        {
            using var host = NewHost();
            var scene = await ArrangeAsync(host);
            EndRun(scene);

            Run(scene);

            Assert.Equal(NoticeText(1), scene.ViewModel.NotIdentifiedText);

            Close(scene);
        });
    }

    [Fact]
    public async Task BesideARunningBatch_TheNoticeAndTheProgressDoNotOverlap()
    {
        await RunUi(async () =>
        {
            using var host = NewHost();
            var scene = await ArrangeAsync(host);
            EndRun(scene);

            host.Resolve<IMessenger>().Send(new BatchQueueProgressMessage { Current = 0, Total = 1, IsRunning = true });
            Ui.Pump();

            var notice = TextBlockShowing(scene.Main, scene.ViewModel.NotIdentifiedText);
            var progress = TextBlockShowing(scene.Main, scene.ViewModel.BatchQueueStatusText);
            Assert.True(notice.IsEffectivelyVisible && progress.IsEffectivelyVisible);
            Assert.False(BoundsIn(scene.Main, notice).Intersects(BoundsIn(scene.Main, progress)));

            Close(scene);
        });
    }

    [Fact]
    public async Task AnUnwatchedRunsEnd_ReloadsTheBookList()
    {
        await RunUi(async () =>
        {
            const string arrivedIsbn = "9780140449136";
            using var host = NewHost();
            var ct = TestContext.Current.CancellationToken;
            var scene = await ArrangeAsync(host);
            var books = scene.ViewModel.BookList.Books;
            // The list's first load is posted: until it has run, it would pick up the arrived book by itself.
            await Ui.PumpUntil(() => books.Any(row => row.BookId == scene.BookId), ct);
            var (arrivedItemId, arrivedBookId) = await AddNotIdentifiedAsync(host, arrivedIsbn);
            Ui.Pump();
            Assert.DoesNotContain(books, row => row.BookId == arrivedBookId);

            Run(scene, arrivedItemId);

            await Ui.PumpUntil(() => books.Any(row => row.BookId == arrivedBookId), ct);

            Close(scene);
        });
    }

    private static TextBlock TextBlockShowing(MainWindow main, string? text)
    {
        Assert.False(string.IsNullOrEmpty(text));
        return Assert.Single(main.Descendants<TextBlock>(), block => block.Text == text);
    }

    private static Rect BoundsIn(Visual root, Control control) =>
        new(control.TranslatePoint(new Point(0, 0), root)!.Value, control.Bounds.Size);

    [Fact]
    public async Task Show_ListsTheRunsBooksAndClearsTheNotice_AndABookOpensInFullDetails()
    {
        await RunUi(async () =>
        {
            FullDetailsWindowViewModel? fullDetails = null;
            using var host = NewHost(services => services.AddTransient(provider =>
                fullDetails = ActivatorUtilities.CreateInstance<FullDetailsWindowViewModel>(provider)));
            var scene = await ArrangeAsync(host);
            EndRun(scene);

            await scene.Main.ButtonFor(scene.ViewModel.ShowNotIdentifiedCommand).ClickAsync();

            Assert.False(scene.ViewModel.ShowNotIdentifiedNotice);
            var window = Assert.Single(scene.Main.OwnedWindows.OfType<NotIdentifiedWindow>());
            var list = (NotIdentifiedWindowViewModel)window.DataContext!;
            var book = Assert.Single(list.Books);
            Assert.Equal(new NotIdentifiedBook(scene.BookId, Isbn, Isbn, Resources.BatchQueue_Failure_NoResults), book);

            await window.ButtonFor(list.OpenCommand).ClickAsync();

            Assert.Equal(scene.BookId, fullDetails?.CurrentBook?.BookId);
            fullDetails!.HasUnsavedChanges = false;

            Close(scene);
        });
    }
}
