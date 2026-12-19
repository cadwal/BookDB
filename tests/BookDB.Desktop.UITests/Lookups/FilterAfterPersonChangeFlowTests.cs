using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using BookDB.Data.DbContexts;
using BookDB.Desktop.Books;
using BookDB.Desktop.Lookups;
using BookDB.Desktop.Messages;
using BookDB.Desktop.UITests.Harness;
using BookDB.Desktop.Windows;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace BookDB.Desktop.UITests.Lookups;

/// <summary>
/// The person tab, the filter panel and the book list on one messenger: a person merge or delete must leave the
/// Author filter naming a person who still exists, with the list, export and print (all read from the list's
/// active facet filters) showing the same books.
/// </summary>
public class FilterAfterPersonChangeFlowTests : HeadlessTest
{
    [Fact]
    public async Task MergingTheFilteredPerson_MovesTheFilterToTheSurvivorAndReloadsTheList()
    {
        var ct = TestContext.Current.CancellationToken;
        var windowService = WindowServiceStub.WithNoEditorsOpen();

        await RunUi(async () =>
        {
            using var host = CreateHost(windowService);
            await SeedData.AddBookAsync(host, "Emma", ["Jane Austen"], ct);
            await SeedData.AddBookAsync(host, "Persuasion", ["Jane Austen"], ct);
            await SeedData.AddBookAsync(host, "Northanger Abbey", ["J. Austen"], ct);
            await SeedData.AddBookAsync(host, "Dune", ["Frank Herbert"], ct);

            var list = host.Resolve<BookListViewModel>();
            var filter = host.Resolve<FilterPanelViewModel>();
            await list.InitializeAsync(ct);
            await filter.LoadFacetsAsync();
            var authors = filter.FacetGroups.Single(g => g.FacetKey == "Author");
            AllValues(authors).Single(v => v.DisplayName == "J. Austen").IsChecked = true;
            Ui.Pump();
            await list.LoadBooksAsync(ct);
            Assert.Equal(["Northanger Abbey"], list.Books.Select(b => b.Title));

            var vm = host.Resolve<ManageLookupsViewModel>();
            await vm.InitializeAsync(null);
            var tab = vm.PersonTab;
            var sourceId = tab.Persons.Single(p => p.DisplayName == "J. Austen").PersonId;
            var survivorId = tab.Persons.Single(p => p.DisplayName == "Jane Austen").PersonId;
            windowService
                .ShowMergeTargetPickerAsync(Arg.Any<string>(), Arg.Any<int>(),
                    Arg.Any<IReadOnlyList<LookupEntryRow>>(), Arg.Any<Window?>())
                .Returns(survivorId);
            tab.SelectedPerson = tab.Persons.Single(p => p.PersonId == sourceId);
            await ((IAsyncRelayCommand)tab.MergePersonCommand).ExecuteAsync(null);
            await tab.SetAsCanonicalCommand.ExecuteAsync("target");
            await ((IAsyncRelayCommand)tab.ConfirmMergeCommand).ExecuteAsync(null);

            await Ui.PumpUntil(() => AllValues(authors).Any(v => v.Id == survivorId && v.IsChecked), ct);
            Ui.Pump();
            await list.LoadBooksAsync(ct);

            var survivor = AllValues(authors).Single(v => v.IsChecked);
            Assert.Equal(survivorId, survivor.Id);
            Assert.Equal(3, survivor.Count);
            Assert.Equal(["Emma", "Northanger Abbey", "Persuasion"], list.Books.Select(b => b.Title).Order());
            Assert.Equal([survivorId], list.ActiveFacetFilters!["Author"]);
        });
    }

    [Fact]
    public async Task DeletingAPerson_ClearsTheirFilterAndReloadsTheList()
    {
        var ct = TestContext.Current.CancellationToken;
        var windowService = WindowServiceStub.WithNoEditorsOpen();
        windowService.ShowDeleteConfirmationAsync(default!, default, default).ReturnsForAnyArgs(true);

        await RunUi(async () =>
        {
            using var host = CreateHost(windowService);
            var emma = await SeedData.AddBookAsync(host, "Emma", ["Jane Austen"], ct);
            await SeedData.AddBookAsync(host, "Dune", ["Frank Herbert"], ct);

            var list = host.Resolve<BookListViewModel>();
            var filter = host.Resolve<FilterPanelViewModel>();
            await list.InitializeAsync(ct);
            await filter.LoadFacetsAsync();
            var authors = filter.FacetGroups.Single(g => g.FacetKey == "Author");
            AllValues(authors).Single(v => v.DisplayName == "Jane Austen").IsChecked = true;
            Ui.Pump();
            await list.LoadBooksAsync(ct);
            Assert.Equal(["Emma"], list.Books.Select(b => b.Title));

            // A person can be deleted only once no book uses them: the book's authorship goes first.
            await RemoveAuthorshipAsync(host, emma.BookId);

            var vm = host.Resolve<ManageLookupsViewModel>();
            await vm.InitializeAsync(null);
            var tab = vm.PersonTab;
            tab.SelectedPerson = tab.Persons.Single(p => p.DisplayName == "Jane Austen");
            await Ui.PumpUntil(() => tab.DeleteCommand.CanExecute(null), ct);
            await ((IAsyncRelayCommand)tab.DeleteCommand).ExecuteAsync(null);

            await Ui.PumpUntil(() => AllValues(authors).Count() == 1, ct);
            Ui.Pump();
            await list.LoadBooksAsync(ct);

            Assert.DoesNotContain(AllValues(authors), v => v.IsChecked);
            Assert.Empty(list.ActiveFacetFilters ?? []);
            Assert.Equal(["Dune", "Emma"], list.Books.Select(b => b.Title).Order());
        });
    }

    [Fact]
    public async Task AnEditThatDropsTheFilteredAuthorsLastBook_ReloadsTheListWithoutTheFilter()
    {
        var ct = TestContext.Current.CancellationToken;

        await RunUi(async () =>
        {
            using var host = CreateHost(WindowServiceStub.WithNoEditorsOpen());
            var emma = await SeedData.AddBookAsync(host, "Emma", ["Jane Austen"], ct);
            await SeedData.AddBookAsync(host, "Dune", ["Frank Herbert"], ct);

            var list = host.Resolve<BookListViewModel>();
            var filter = host.Resolve<FilterPanelViewModel>();
            await list.InitializeAsync(ct);
            await filter.LoadFacetsAsync();
            var authors = filter.FacetGroups.Single(g => g.FacetKey == "Author");
            AllValues(authors).Single(v => v.DisplayName == "Jane Austen").IsChecked = true;
            Ui.Pump();
            await list.LoadBooksAsync(ct);
            Assert.Equal(["Emma"], list.Books.Select(b => b.Title));

            await RemoveAuthorshipAsync(host, emma.BookId);
            host.Resolve<IMessenger>().Send(new BookSavedMessage(emma.BookId));

            await Ui.PumpUntil(() => AllValues(authors).Count() == 1, ct);
            Ui.Pump();
            await list.LoadBooksAsync(ct);

            Assert.DoesNotContain(AllValues(authors), v => v.IsChecked);
            Assert.Empty(list.ActiveFacetFilters ?? []);
            Assert.Equal(["Dune", "Emma"], list.Books.Select(b => b.Title).Order());
        });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MergingIntoAPerson_ShowsTheOthersBooksUnderTheirName(bool filteredOnThem)
    {
        var ct = TestContext.Current.CancellationToken;
        var windowService = WindowServiceStub.WithNoEditorsOpen();

        await RunUi(async () =>
        {
            using var host = CreateHost(windowService);
            await SeedData.AddBookAsync(host, "Emma", ["Jane Austen"], ct);
            await SeedData.AddBookAsync(host, "Northanger Abbey", ["J. Austen"], ct);

            var list = host.Resolve<BookListViewModel>();
            var filter = host.Resolve<FilterPanelViewModel>();
            await list.InitializeAsync(ct);
            await filter.LoadFacetsAsync();
            if (filteredOnThem)
                AllValues(filter.FacetGroups.Single(g => g.FacetKey == "Author")).Single(v => v.DisplayName == "Jane Austen").IsChecked = true;
            Ui.Pump();
            await list.LoadBooksAsync(ct);
            Assert.Equal(filteredOnThem ? 1 : 2, list.Books.Count);

            var vm = host.Resolve<ManageLookupsViewModel>();
            await vm.InitializeAsync(null);
            var tab = vm.PersonTab;
            windowService
                .ShowMergeTargetPickerAsync(Arg.Any<string>(), Arg.Any<int>(),
                    Arg.Any<IReadOnlyList<LookupEntryRow>>(), Arg.Any<Window?>())
                .Returns(tab.Persons.Single(p => p.DisplayName == "Jane Austen").PersonId);
            tab.SelectedPerson = tab.Persons.Single(p => p.DisplayName == "J. Austen");
            await ((IAsyncRelayCommand)tab.MergePersonCommand).ExecuteAsync(null);
            await tab.SetAsCanonicalCommand.ExecuteAsync("target");
            await ((IAsyncRelayCommand)tab.ConfirmMergeCommand).ExecuteAsync(null);

            await Ui.PumpUntil(
                () => list.Books.Count == 2 && list.Books.All(book => book.AuthorDisplay == list.Books[0].AuthorDisplay), ct);
        });
    }

    private static TestHost CreateHost(IWindowService windowService) =>
        TestHost.Create(s =>
        {
            s.AddSingleton(windowService);
            s.AddSingleton<IMessenger>(new WeakReferenceMessenger());
        });

    private static async Task RemoveAuthorshipAsync(TestHost host, int bookId)
    {
        var factory = host.Resolve<IDbContextFactory<BookDbContext>>();
        await using var db = await factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        await db.BookContributors.Where(c => c.BookId == bookId)
            .ExecuteDeleteAsync(TestContext.Current.CancellationToken);
    }

    private static IEnumerable<FacetValueViewModel> AllValues(FacetGroupViewModel group) =>
        group.IsGrouped
            ? group.LetterGroups.SelectMany(letterGroup => letterGroup.AllValues)
            : group.Values;
}
