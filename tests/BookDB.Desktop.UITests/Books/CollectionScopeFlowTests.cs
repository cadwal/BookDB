using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using BookDB.Desktop.Books;
using BookDB.Desktop.Lookups;
using BookDB.Desktop.Messages;
using BookDB.Desktop.UITests.Harness;
using BookDB.Logic.Books;
using BookDB.Logic.Lookups;
using BookDB.Desktop.Windows;
using BookDB.Models.Entities;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace BookDB.Desktop.UITests.Books;

/// <summary>
/// Collection scoping: the selector's checked set drives which books the list shows, an empty selection is
/// vetoed (the last valid selection is restored), and the context menu's Move-to-Collection reassigns the
/// selected books — moving a book out of the current scope makes it leave the visible list.
/// </summary>
public class CollectionScopeFlowTests : HeadlessTest
{
    [Fact]
    public async Task SelectorScopesTheList_MoveReassigns_EmptySelectionIsVetoed()
    {
        var ct = TestContext.Current.CancellationToken;

        await RunUi(async () =>
        {
            using var host = TestHost.Create();
            var shelfA = await SeedData.AddCollectionAsync(host, "Shelf A", ct);
            var shelfB = await SeedData.AddCollectionAsync(host, "Shelf B", ct);
            var bookService = host.Resolve<IBookService>();
            var inA = await bookService.AddBookAsync(new Book { Title = "In A", CollectionId = shelfA.CollectionId }, ct);
            await bookService.AddBookAsync(new Book { Title = "In B", CollectionId = shelfB.CollectionId }, ct);

            var list = host.Resolve<BookListViewModel>();
            await list.InitializeAsync(ct); // caches the collections for the Move-to submenu

            // First-run selector state: every collection checked (as MainWindow initializes it).
            var selector = host.Resolve<CollectionSelectorViewModel>();
            var view = new CollectionSelectorView { DataContext = selector };
            var window = view.Host();
            var collections = await host.Resolve<ILookupService>().GetCollectionsAsync(ct);
            selector.Initialize(collections, collections.Select(c => c.CollectionId).ToHashSet());
            await list.LoadBooksAsync(ct);
            Assert.Equal(2, list.Books.Count);

            // Unchecking Shelf B narrows the list to Shelf A's book; the summary names only checked shelves.
            selector.CollectionItems.Single(i => i.Id == shelfB.CollectionId).IsSelected = false;
            Ui.Pump();
            await list.LoadBooksAsync(ct);
            Assert.Equal("In A", Assert.Single(list.Books).Title);
            Assert.Contains("Shelf A", selector.SelectionSummary);
            Assert.DoesNotContain("Shelf B", selector.SelectionSummary);

            // Move-to-Collection: the submenu marks the book's current collection; moving it to the
            // (unchecked) Shelf B reassigns it and it drops out of the current scope.
            list.UpdateSelectedBooks(new[] { list.Books.Single() });
            var entries = list.CollectionMenuEntries;
            Assert.True(entries.Single(e => e.CollectionId == shelfA.CollectionId).IsCurrentCollection);
            Assert.False(entries.Single(e => e.CollectionId == shelfB.CollectionId).IsCurrentCollection);
            Assert.True(list.MoveToCollectionCommand.CanExecute(shelfB.CollectionId));
            await list.MoveToCollectionCommand.ExecuteAsync(shelfB.CollectionId);

            var moved = await bookService.GetBookByIdAsync(inA.BookId, ct);
            Assert.Equal(shelfB.CollectionId, moved!.CollectionId);
            await list.LoadBooksAsync(ct);
            Assert.Empty(list.Books); // moved outside the checked scope

            // Unchecking everything is vetoed: the last valid selection comes back (the revert is posted).
            foreach (var item in selector.CollectionItems.Where(i => i.IsSelected).ToList())
                item.IsSelected = false;
            await Ui.PumpUntil(() => selector.CollectionItems.Any(i => i.IsSelected), ct);
            window.Close();
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AMoveThatWasDeclined_LeavesNoCheckMarkOnTheCollectionChosen(bool fails)
    {
        var ct = TestContext.Current.CancellationToken;
        var windowService = Substitute.For<IWindowService>();
        var answer = new TaskCompletionSource<bool>();
        windowService.CloseBookEditorsAsync().Returns(answer.Task);

        await RunUi(async () =>
        {
            using var host = TestHost.Create(s => s.AddSingleton(windowService));
            await SeedData.AddBookAsync(host, "One", ct);
            await SeedData.AddBookAsync(host, "Two", ct);
            var list = host.Resolve<BookListViewModel>();
            await list.InitializeAsync(ct);
            await list.LoadBooksAsync(ct);
            var view = new BookListView { DataContext = list };
            var window = view.Host();
            list.UpdateSelectedBooks(list.Books.ToList());

            var grid = view.Find<DataGrid>("BooksGrid");
            var menu = grid.ContextMenu!;
            menu.Open(grid);
            Ui.Pump();
            var move = menu.Items.OfType<MenuItem>().Single(item => ReferenceEquals(item.ItemsSource, list.CollectionMenuEntries));
            move.Open();
            Ui.Pump();
            MenuItem Entry() => (MenuItem)move.ContainerFromIndex(1)!;
            Assert.False(Entry().IsChecked);

            var popup = TopLevel.GetTopLevel(Entry())!;
            var centre = Entry().TranslatePoint(new(Entry().Bounds.Width / 2, Entry().Bounds.Height / 2), popup)!.Value;
            popup.MouseMove(centre);
            popup.MouseDown(centre, MouseButton.Left);
            popup.MouseUp(centre, MouseButton.Left);
            Ui.Pump();
            await windowService.Received(1).CloseBookEditorsAsync();
            Assert.True(Entry().IsChecked); // the click's own mark, while the question is up

            if (fails)
                answer.SetException(new System.InvalidOperationException("The question failed."));
            else
                answer.SetResult(false);
            await Ui.PumpUntil(() => !list.MoveToCollectionCommand.IsRunning, ct);
            move.Open();
            Ui.Pump();
            Assert.Equal(list.CollectionMenuEntries.Count, move.ItemCount);
            Assert.All(Enumerable.Range(0, move.ItemCount), i => Assert.False(((MenuItem)move.ContainerFromIndex(i)!).IsChecked));
            window.Close();
        });
    }

    [Fact]
    public async Task CollectionsChangedInManageLookups_AreTheOnesTheMenuLists()
    {
        var ct = TestContext.Current.CancellationToken;

        await RunUi(async () =>
        {
            using var host = TestHost.Create(s => s.AddSingleton(WindowServiceStub.WithNoEditorsOpen()));
            var list = host.Resolve<BookListViewModel>();
            await list.InitializeAsync(ct);
            var lookups = host.Resolve<ManageLookupsViewModel>();
            await lookups.InitializeAsync(null);
            var tab = lookups.CollectionTab;
            var service = host.Resolve<ILookupManagementService>();
            string[] Names() => [.. list.CollectionMenuEntries.Select(entry => entry.Name)];
            var before = Names();
            Assert.Equal(3, before.Length);

            tab.SelectedEntry = tab.Entries[^1];
            await tab.MoveUpCommand.ExecuteAsync(null);
            await Ui.PumpUntil(() => Names().SequenceEqual([before[0], before[2], before[1]]), ct);

            await service.MergeCollectionsAsync(tab.Entries[0].Id, tab.Entries[1].Id, ct);
            host.Resolve<IMessenger>().Send(new CollectionsChangedMessage(tab.Entries[0].Id, tab.Entries[1].Id));
            await Ui.PumpUntil(() => Names().SequenceEqual([before[2], before[1]]), ct);
        });
    }
}
