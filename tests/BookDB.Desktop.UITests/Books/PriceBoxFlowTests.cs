using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Threading;
using BookDB.Desktop.Books;
using BookDB.Desktop.Localization;
using BookDB.Desktop.UITests.Harness;
using BookDB.Logic.Books;
using BookDB.Models.Entities;
using Xunit;

namespace BookDB.Desktop.UITests.Books;

/// <summary>
/// The editor's price boxes show a price with its currency's decimals, in the user's number form: SQLite gives back
/// 12.50 as 12.5, and the box shows it as 12,50 in Swedish. Display only: opening a book does not mark it changed.
/// </summary>
public class PriceBoxFlowTests : HeadlessTest
{
    [Theory]
    [InlineData("sv-SE", "12,50")]
    [InlineData("en-GB", "12.50")]
    public async Task AStoredPrice_IsShownWithItsCurrencysDecimals_InTheUsersNumberForm(string cultureName, string shown)
    {
        var ct = TestContext.Current.CancellationToken;
        await RunUi(async () =>
        {
            using var culture = new CultureScope(cultureName);
            using var host = TestHost.Create();
            var (vm, window) = await OpenAsync(host, new Book { Title = "Priced", PurchasePrice = 12.50m, PurchaseCurrency = "SEK" }, ct);

            Assert.Equal(shown, window.Find<TextBox>("PurchasePrice").Text);
            Assert.False(vm.HasUnsavedChanges);
            window.Close();
        });
    }

    [Fact]
    public async Task AYenPrice_IsShownWithoutDecimals_AndAPriceWithNoCurrencyWithTwo()
    {
        var ct = TestContext.Current.CancellationToken;
        await RunUi(async () =>
        {
            using var culture = new CultureScope("en-GB");
            using var host = TestHost.Create();
            var (vm, window) = await OpenAsync(host,
                new Book { Title = "Priced", ListPrice = 1200.00m, ListPriceCurrency = "JPY", SalePrice = 3.5m }, ct);

            Assert.Equal("1200", window.Find<TextBox>("ListPrice").Text);
            Assert.Equal("3.50", window.Find<TextBox>("SalePrice").Text);
            Assert.False(vm.HasUnsavedChanges);
            window.Close();
        });
    }

    [Fact]
    public async Task ATypedPrice_TakesItsCurrencysDecimals_WhenTheBoxIsLeft_AndSavesTheAmountTyped()
    {
        var ct = TestContext.Current.CancellationToken;
        await RunUi(async () =>
        {
            using var culture = new CultureScope("sv-SE");
            using var host = TestHost.Create();
            await host.Resolve<IDefaultCurrencyService>().SetAsync("SEK", ct);
            var (vm, window) = await OpenAsync(host, new Book { Title = "Unpriced" }, ct);
            var price = window.Find<TextBox>("PurchasePrice");

            window.TypeInto(price, "12,5");

            // The default currency filled in while typing does not re-show the amount under the caret
            Assert.Equal("SEK", vm.EditPurchaseCurrency.Text);
            Assert.Equal("12,5", price.Text);

            window.Find<TextBox>("ListPrice").Focus();
            Ui.Pump();

            Assert.Equal("12,50", price.Text);
            await vm.SaveCommand.ExecuteAsync(null);
            var saved = await host.Resolve<IBookService>().GetBookByIdAsync(vm.CurrentBook!.BookId, ct);
            Assert.Equal(12.5m, saved!.PurchasePrice);
            Assert.Equal("SEK", saved.PurchaseCurrency);
            window.Close();
        });
    }

    [Fact]
    public async Task ChangingThePricesCurrency_ReshowsThePrice()
    {
        var ct = TestContext.Current.CancellationToken;
        await RunUi(async () =>
        {
            using var culture = new CultureScope("en-GB");
            using var host = TestHost.Create();
            var (vm, window) = await OpenAsync(host, new Book { Title = "Priced", SalePrice = 1200m, SalePriceCurrency = "SEK" }, ct);
            Assert.Equal("1200.00", window.Find<TextBox>("SalePrice").Text);

            window.RetypeInto(window.Find<CurrencyBox>("SalePriceCurrency").Find<TextBox>(), "JPY");

            Assert.Equal("1200", window.Find<TextBox>("SalePrice").Text);
            Assert.Equal(1200m, vm.EditSalePrice.Value);
            vm.HasUnsavedChanges = false;
            window.Close();
        });
    }

    private static async Task<(FullDetailsWindowViewModel ViewModel, Window Window)> OpenAsync(
        TestHost host, Book seed, CancellationToken ct)
    {
        var book = await host.Resolve<IBookService>().AddBookWithContributorsAsync(seed, [], ct);
        var vm = host.Resolve<FullDetailsWindowViewModel>();
        Assert.True(await vm.LoadBookAsync(book.BookId));
        var window = new FullDetailsWindow { DataContext = vm };
        window.Show();
        Ui.Pump();
        window.Descendants<TabItem>().First(item => Equals(item.Header, Resources.Tab_Acquisition)).IsSelected = true;
        Ui.Pump();
        Dispatcher.UIThread.RunJobs(DispatcherPriority.ApplicationIdle);
        Ui.Pump();
        return (vm, window);
    }
}
