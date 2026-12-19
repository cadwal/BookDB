using System.Threading.Tasks;
using Avalonia.Controls;
using BookDB.Desktop.Books;
using BookDB.Desktop.UITests.Harness;
using Xunit;

namespace BookDB.Desktop.UITests.Books;

/// <summary>
/// The list view pages in the rest of the library as its rows near the bottom, through the DataGrid's
/// <see cref="InfiniteScrollBehavior"/>. The grid view's paging has its own test, in
/// <see cref="CoverGridViewTests"/>; before this one, the list's was reached only by a reload that happened to
/// outlive the behavior's debounce, and nothing asserted on it.
/// </summary>
public class ListPagingFlowTests : HeadlessTest
{
    [Fact]
    public Task ScrollingTheListToTheBottom_LoadsTheNextPage() => RunUi(async () =>
    {
        var ct = TestContext.Current.CancellationToken;
        using var host = TestHost.Create();
        for (int i = 1; i <= 150; i++)
            await SeedData.AddBookAsync(host, $"Book {i:D3}", ct);

        var vm = host.Resolve<BookListViewModel>();
        await vm.LoadBooksAsync(ct);
        Assert.Equal(100, vm.Books.Count);   // first page only
        Assert.False(vm.IsAllLoaded);

        var view = new BookListView { DataContext = vm };
        var window = new Window { Content = view, Width = 900, Height = 640 };
        window.Show();
        Ui.Pump();

        var dataGrid = view.Find<DataGrid>("BooksGrid");
        Assert.True(dataGrid.IsVisible);
        dataGrid.ScrollIntoView(vm.Books[^1], null);
        Ui.Pump();

        // The behavior waits out its debounce before asking, so the wait is on the page arriving, not a clock.
        await Ui.PumpUntil(() => vm.IsAllLoaded, ct, timeoutMs: 10_000);
        Assert.Equal(150, vm.Books.Count);

        window.Close();
    });
}
