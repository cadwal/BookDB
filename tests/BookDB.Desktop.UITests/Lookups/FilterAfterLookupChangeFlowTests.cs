using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using BookDB.Desktop.Books;
using BookDB.Desktop.Lookups;
using BookDB.Desktop.Messages;
using BookDB.Desktop.UITests.Harness;
using BookDB.Desktop.Windows;
using BookDB.Logic.Books;
using BookDB.Logic.Lookups;
using BookDB.Models.Entities;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace BookDB.Desktop.UITests.Lookups;

/// <summary>
/// A publisher (as every other list entry) merged, renamed or deleted in Manage Lookups, with the filter panel and the
/// book list on the same messenger: the filter names an entry that exists, and the list shows its books and its name.
/// </summary>
public class FilterAfterLookupChangeFlowTests : HeadlessTest
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task MergingTheFilteredPublisher_MovesTheFilterToTheOneKept()
    {
        var windowService = WindowServiceStub.WithNoEditorsOpen();

        await RunUi(async () =>
        {
            using var host = CreateHost(windowService);
            var (kept, merged) = await SeedTwoPublishersAsync(host);
            var (list, publishers) = await OpenFilteredAsync(host, merged);
            Assert.Equal(["Dune"], Titles(list));

            await MergeAsync(host, windowService, merged, kept);

            await Ui.PumpUntil(() => Titles(list).Count == 2, Token);
            Assert.Equal([kept], Checked(publishers));
            Assert.Equal([kept], list.ActiveFacetFilters!["Publisher"]);
        });
    }

    [Fact]
    public async Task MergingIntoTheFilteredPublisher_AddsTheOthersBooksToTheList()
    {
        var windowService = WindowServiceStub.WithNoEditorsOpen();

        await RunUi(async () =>
        {
            using var host = CreateHost(windowService);
            var (kept, merged) = await SeedTwoPublishersAsync(host);
            var (list, publishers) = await OpenFilteredAsync(host, kept);
            Assert.Equal(["Emma"], Titles(list));

            await MergeAsync(host, windowService, merged, kept);

            await Ui.PumpUntil(() => Titles(list).Count == 2, Token);
            Assert.Equal([kept], Checked(publishers));
        });
    }

    [Fact]
    public async Task DeletingTheFilteredPublisher_ClearsTheFilter()
    {
        var windowService = WindowServiceStub.WithNoEditorsOpen();
        windowService.ShowDeleteConfirmationAsync(default!).ReturnsForAnyArgs(true);

        await RunUi(async () =>
        {
            using var host = CreateHost(windowService);
            var (_, filtered) = await SeedTwoPublishersAsync(host);
            var (list, publishers) = await OpenFilteredAsync(host, filtered);

            // Only an entry no book uses can be deleted; nothing has told the filter panel that the book is gone.
            var books = host.Resolve<IBookService>();
            await books.DeleteBooksAsync([list.Books.Single().BookId], Token);
            var tab = await OpenPublisherTabAsync(host);
            tab.SelectedEntry = tab.Entries.Single(entry => entry.Id == filtered);
            await Ui.PumpUntil(() => tab.DeleteCommand.CanExecute(null), Token);
            await tab.DeleteCommand.ExecuteAsync(null);

            await Ui.PumpUntil(() => Titles(list).SequenceEqual(["Emma"]), Token);
            Assert.Empty(Checked(publishers));
            Assert.Empty(list.ActiveFacetFilters ?? []);
        });
    }

    [Fact]
    public async Task RenamingAPublisher_ShowsTheNewNameInTheList()
    {
        await RunUi(async () =>
        {
            using var host = CreateHost(WindowServiceStub.WithNoEditorsOpen());
            var (kept, _) = await SeedTwoPublishersAsync(host);
            var list = host.Resolve<BookListViewModel>();
            await list.InitializeAsync(Token);
            await list.LoadBooksAsync(Token);

            var tab = await OpenPublisherTabAsync(host);
            tab.SelectedEntry = tab.Entries.Single(entry => entry.Id == kept);
            tab.EditName = "Renamed House";
            await tab.SaveCommand.ExecuteAsync(null);

            await Ui.PumpUntil(() => list.Books.Any(book => book.PublisherName == "Renamed House"), Token);
        });
    }

    [Fact]
    public async Task TwoReloadsAtOnce_ListEveryValueOnce_AndEndOnTheLatestCounts()
    {
        var waiting = new List<TaskCompletionSource<IReadOnlyList<FacetCount>>>();
        var search = Substitute.For<IBookSearchService>();
        search.GetFacetCountsAsync(default!, default!, Token).ReturnsForAnyArgs(_ =>
        {
            var counts = new TaskCompletionSource<IReadOnlyList<FacetCount>>();
            waiting.Add(counts);
            return counts.Task;
        });

        await RunUi(async () =>
        {
            using var host = TestHost.Create(services => services
                .AddSingleton(search)
                .AddSingleton<IMessenger>(new WeakReferenceMessenger()));
            var filter = host.Resolve<FilterPanelViewModel>();
            var first = filter.LoadFacetsAsync();
            var second = filter.LoadFacetsAsync();

            // The calls waiting at once are answered last to first, as a server may; a later call counts more.
            var answered = 0;
            while (!first.IsCompleted || !second.IsCompleted)
            {
                var unanswered = waiting.Skip(answered).ToList();
                Assert.NotEmpty(unanswered);
                for (var index = unanswered.Count - 1; index >= 0; index--)
                    unanswered[index].SetResult([new FacetCount(1, "Only", answered + index)]);
                answered += unanswered.Count;
                Ui.Pump();
            }
            await Task.WhenAll(first, second);

            Assert.All(filter.FacetGroups, group => Assert.Single(AllValues(group)));
            Assert.Equal(
                Enumerable.Range(filter.FacetGroups.Count, filter.FacetGroups.Count),
                filter.FacetGroups.Select(group => AllValues(group).Single().Count));
        });
    }

    [Fact]
    public async Task CountsThatCannotBeReadAfterAMerge_LeaveTheFilterToMoveAtTheNextReload()
    {
        var unreadable = false;
        var search = Substitute.For<IBookSearchService>();
        search.GetFacetCountsAsync(default!, default!, Token).ReturnsForAnyArgs(_ => unreadable
            ? Task.FromException<IReadOnlyList<FacetCount>>(new System.InvalidOperationException("unreadable"))
            : Task.FromResult<IReadOnlyList<FacetCount>>([new FacetCount(1, "Kept", 1), new FacetCount(2, "Merged", 1)]));

        await RunUi(async () =>
        {
            using var host = TestHost.Create(services => services
                .AddSingleton(search)
                .AddSingleton<IMessenger>(new WeakReferenceMessenger()));
            var filter = host.Resolve<FilterPanelViewModel>();
            await filter.LoadFacetsAsync();
            var publishers = filter.FacetGroups.Single(group => group.FacetKey == "Publisher");
            AllValues(publishers).Single(value => value.Id == 2).IsChecked = true;

            filter.Receive(new LookupMergedMessage("Publisher", 2, 1));
            unreadable = true;
            await Assert.ThrowsAsync<System.InvalidOperationException>(filter.LoadFacetsAsync);
            unreadable = false;
            await filter.LoadFacetsAsync();

            Assert.Equal([1], Checked(publishers));
        });
    }

    private static TestHost CreateHost(IWindowService windowService) =>
        TestHost.Create(services => services
            .AddSingleton(windowService)
            .AddSingleton<IMessenger>(new WeakReferenceMessenger()));

    private static async Task<(int Kept, int Merged)> SeedTwoPublishersAsync(TestHost host)
    {
        var lookups = host.Resolve<ILookupService>();
        var kept = await lookups.AddAsync(new Publisher { Name = "Kept House" }, Token);
        var merged = await lookups.AddAsync(new Publisher { Name = "Other House" }, Token);
        var books = host.Resolve<IBookService>();
        await books.AddBookAsync(new Book { Title = "Emma", PublisherId = kept.PublisherId }, Token);
        await books.AddBookAsync(new Book { Title = "Dune", PublisherId = merged.PublisherId }, Token);
        return (kept.PublisherId, merged.PublisherId);
    }

    private static async Task<(BookListViewModel List, FacetGroupViewModel Publishers)> OpenFilteredAsync(
        TestHost host, int publisherId)
    {
        var list = host.Resolve<BookListViewModel>();
        var filter = host.Resolve<FilterPanelViewModel>();
        await list.InitializeAsync(Token);
        await filter.LoadFacetsAsync();
        var publishers = filter.FacetGroups.Single(group => group.FacetKey == "Publisher");
        AllValues(publishers).Single(value => value.Id == publisherId).IsChecked = true;
        await Ui.PumpUntil(() => list.Books.Count == 1, Token);
        return (list, publishers);
    }

    private static async Task<LookupTabViewModel> OpenPublisherTabAsync(TestHost host)
    {
        var manageLookups = host.Resolve<ManageLookupsViewModel>();
        await manageLookups.InitializeAsync(null);
        return manageLookups.PublisherTab;
    }

    private static async Task MergeAsync(TestHost host, IWindowService windowService, int sourceId, int targetId)
    {
        windowService
            .ShowMergeTargetPickerAsync(Arg.Any<string>(), Arg.Any<int>(), Arg.Any<IReadOnlyList<LookupEntryRow>>(), Arg.Any<Window?>())
            .Returns(targetId);
        var tab = await OpenPublisherTabAsync(host);
        tab.SelectedEntry = tab.Entries.Single(entry => entry.Id == sourceId);
        await ((IAsyncRelayCommand)tab.MergeIntoCommand!).ExecuteAsync(null);
    }

    private static List<string> Titles(BookListViewModel list) => list.Books.Select(book => book.Title).Order().ToList();

    private static IEnumerable<int> Checked(FacetGroupViewModel group) =>
        AllValues(group).Where(value => value.IsChecked).Select(value => value.Id);

    private static IEnumerable<FacetValueViewModel> AllValues(FacetGroupViewModel group) =>
        group.IsGrouped ? group.LetterGroups.SelectMany(letterGroup => letterGroup.AllValues) : group.Values;
}
