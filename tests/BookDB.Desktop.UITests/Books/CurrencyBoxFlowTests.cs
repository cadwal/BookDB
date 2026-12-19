using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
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
/// The editor's currency boxes, driven by real typing in Full Details: a typed code is upper-cased, a code the
/// catalogue lacks is shown as an error and keeps the book from saving, a value stored before codes were enforced is
/// flagged and kept, and a new price takes the library's default currency.
/// </summary>
public class CurrencyBoxFlowTests : HeadlessTest
{
    [Fact]
    public async Task ACodeTypedInLowerCase_IsTheCode()
    {
        var ct = TestContext.Current.CancellationToken;
        await RunUi(async () =>
        {
            using var host = TestHost.Create();
            var (vm, window) = await OpenAsync(host, new Book { Title = "Priced", PurchasePrice = 10m }, ct);

            window.TypeInto(InnerText(window, "PurchaseCurrency"), "sek");

            Assert.Equal("SEK", vm.EditPurchaseCurrency.Text);
            Assert.Equal("SEK", InnerText(window, "PurchaseCurrency").Text);
            Assert.False(HasErrors(window, "PurchaseCurrency"));
            Assert.True(vm.SaveCommand.CanExecute(null));
            vm.HasUnsavedChanges = false;
            window.Close();
        });
    }

    [Fact]
    public async Task ACodeTheCatalogueLacks_IsShownAsAnError_AndTheBookDoesNotSave()
    {
        var ct = TestContext.Current.CancellationToken;
        await RunUi(async () =>
        {
            using var host = TestHost.Create();
            var (vm, window) = await OpenAsync(host, new Book { Title = "Priced", ListPrice = 10m, ListPriceCurrency = "EUR" }, ct);

            var priceHeight = window.Find<TextBox>("ListPrice").Bounds.Height;
            window.RetypeInto(InnerText(window, "ListPriceCurrency"), "XYZ");

            Assert.True(HasErrors(window, "ListPriceCurrency"));
            AssertErrorBesideTheBox(window, "ListPriceCurrency");
            // The message is not put under the box, which would make the price's row taller
            Assert.Equal(priceHeight, window.Find<TextBox>("ListPrice").Bounds.Height);
            Assert.False(vm.SaveCommand.CanExecute(null));
            Assert.False(window.ButtonFor(vm.SaveCommand).IsEffectivelyEnabled);

            window.RetypeInto(InnerText(window, "ListPriceCurrency"), "usd");
            Assert.False(HasErrors(window, "ListPriceCurrency"));
            Assert.True(vm.SaveCommand.CanExecute(null));
            vm.HasUnsavedChanges = false;
            window.Close();
        });
    }

    [Fact]
    public async Task AnIncompleteCode_IsShownAsAnError_WhenTheBoxIsLeft()
    {
        var ct = TestContext.Current.CancellationToken;
        await RunUi(async () =>
        {
            using var host = TestHost.Create();
            var (vm, window) = await OpenAsync(host, new Book { Title = "Priced", SalePrice = 10m }, ct);

            window.TypeInto(InnerText(window, "SalePriceCurrency"), "SE");
            Assert.False(HasErrors(window, "SalePriceCurrency"));
            Assert.False(vm.SaveCommand.CanExecute(null));

            InnerText(window, "PurchaseCurrency").Focus();
            Ui.Pump();

            Assert.True(HasErrors(window, "SalePriceCurrency"));
            AssertErrorBesideTheBox(window, "SalePriceCurrency");
            vm.HasUnsavedChanges = false;
            window.Close();
        });
    }

    [Fact]
    public async Task AStoredValueThatIsNotACode_IsFlagged_AndSavesUnchanged()
    {
        var ct = TestContext.Current.CancellationToken;
        await RunUi(async () =>
        {
            using var host = TestHost.Create();
            var (vm, window) = await OpenAsync(host, new Book { Title = "Yen", PurchasePrice = 1200m, PurchaseCurrency = "¥" }, ct);

            Assert.Equal("¥", InnerText(window, "PurchaseCurrency").Text);
            var notice = window.Find<CurrencyBox>("PurchaseCurrency").Find<Image>("CurrencyNotice");
            Assert.True(notice.IsEffectivelyVisible);
            Assert.Equal(Resources.CurrencyBox_StoredNotACode, ToolTip.GetTip(notice));
            Assert.False(window.Find<CurrencyBox>("ListPriceCurrency").Find<Image>("CurrencyNotice").IsEffectivelyVisible);
            Assert.False(HasErrors(window, "PurchaseCurrency"));
            Assert.False(window.Find<CurrencyBox>("PurchaseCurrency").Find<TextBlock>("CurrencyError").IsEffectivelyVisible);

            vm.EditTitle = "Yen, edited";
            await vm.SaveCommand.ExecuteAsync(null);

            var saved = await host.Resolve<IBookService>().GetBookByIdAsync(vm.CurrentBook!.BookId, ct);
            Assert.Equal("Yen, edited", saved!.Title);
            Assert.Equal("¥", saved.PurchaseCurrency);
            window.Close();
        });
    }

    [Fact]
    public async Task APriceTypedBesideAnEmptyCurrency_TakesTheDefault_WhileOpeningABookChangesNothing()
    {
        var ct = TestContext.Current.CancellationToken;
        await RunUi(async () =>
        {
            using var host = TestHost.Create();
            await host.Resolve<IDefaultCurrencyService>().SetAsync("AUD", ct);
            var (vm, window) = await OpenAsync(host, new Book { Title = "Unpriced", ListPrice = 5m }, ct);
            Dispatcher.UIThread.RunJobs(DispatcherPriority.ApplicationIdle);
            Ui.Pump();

            // A price already there without a currency is left as it is: filling it on open would mark every book dirty
            Assert.Equal(string.Empty, vm.EditListPriceCurrency.Text);
            Assert.False(vm.HasUnsavedChanges);

            window.TypeInto(window.Find<TextBox>("PurchasePrice"), "12");

            Assert.Equal(12m, vm.EditPurchasePrice.Value);
            Assert.Equal("AUD", vm.EditPurchaseCurrency.Text);
            Assert.Equal(string.Empty, vm.EditListPriceCurrency.Text);
            vm.HasUnsavedChanges = false;
            window.Close();
        });
    }

    /// <summary>A default filled in beside a price is the book's own once it is saved, or once another book is loaded.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ACurrencyFilledByDefault_StaysWhenThePriceIsEmptied_AfterASaveOrALoad(bool loadAnother)
    {
        var ct = TestContext.Current.CancellationToken;
        await RunUi(async () =>
        {
            using var host = TestHost.Create();
            await host.Resolve<IDefaultCurrencyService>().SetAsync("AUD", ct);
            var (vm, window) = await OpenAsync(host, new Book { Title = "Unpriced" }, ct);
            window.TypeInto(window.Find<TextBox>("PurchasePrice"), "12");
            Assert.Equal("AUD", vm.EditPurchaseCurrency.Text);

            if (loadAnother)
            {
                vm.HasUnsavedChanges = false;
                var priced = await host.Resolve<IBookService>().AddBookWithContributorsAsync(
                    new Book { Title = "Priced", PurchasePrice = 7m, PurchaseCurrency = "AUD" }, [], ct);
                Assert.True(await vm.LoadBookAsync(priced.BookId));
            }
            else
            {
                await vm.SaveCommand.ExecuteAsync(null);
            }
            vm.EditPurchasePrice.Text = string.Empty;

            Assert.Equal("AUD", vm.EditPurchaseCurrency.Text);
            vm.HasUnsavedChanges = false;
            window.Close();
        });
    }

    [Fact]
    public async Task TheList_OffersTheDefaultFirst()
    {
        var ct = TestContext.Current.CancellationToken;
        await RunUi(async () =>
        {
            using var host = TestHost.Create();
            await host.Resolve<IDefaultCurrencyService>().SetAsync("SEK", ct);
            var (_, window) = await OpenAsync(host, new Book { Title = "Priced" }, ct);

            var box = window.Find<CurrencyBox>("SalePriceCurrency").Find<AutoCompleteBox>("CurrencyText");
            Assert.True(box.Bounds.Width >= 100, $"the box is {box.Bounds.Width} wide");
            box.IsDropDownOpen = true;
            Ui.Pump();

            var first = box.ItemsSource!.Cast<CurrencyOption>().First();
            Assert.Equal("SEK", first.Code);
            Assert.Contains("kr", first.SymbolsText, StringComparison.Ordinal);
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
        return (vm, window);
    }

    private static TextBox InnerText(Window window, string boxName)
        => window.Find<CurrencyBox>(boxName).Find<TextBox>();

    private static void AssertErrorBesideTheBox(Window window, string boxName)
    {
        var box = window.Find<CurrencyBox>(boxName);
        var text = box.Find<AutoCompleteBox>("CurrencyText");
        var error = box.Find<TextBlock>("CurrencyError");
        var notice = box.Find<Image>("CurrencyNotice");
        Assert.True(error.IsEffectivelyVisible);
        Assert.True(notice.IsEffectivelyVisible);
        Assert.Equal(Resources.CurrencyBox_NotACode, error.Text);
        Assert.Equal(Resources.CurrencyBox_NotACode, ToolTip.GetTip(notice));
        var textRight = text.TranslatePoint(new Point(text.Bounds.Width, 0), window)!.Value.X;
        Assert.True(notice.TranslatePoint(default, window)!.Value.X >= textRight, "the warning sits right of the box");
        Assert.True(error.TranslatePoint(default, window)!.Value.X > notice.TranslatePoint(default, window)!.Value.X);
    }

    private static bool HasErrors(Window window, string boxName)
        => DataValidationErrors.GetHasErrors(window.Find<CurrencyBox>(boxName).Find<AutoCompleteBox>("CurrencyText"));
}
