using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Threading;
using BookDB.Desktop.Books;
using BookDB.Desktop.Localization;
using BookDB.Desktop.UITests.Harness;
using BookDB.Desktop.Windows;
using BookDB.Logic.Books;
using BookDB.Models.Entities;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace BookDB.Desktop.UITests.Books;

/// <summary>
/// A box that takes a number or a date says so in the user's language when the text is not one, and the text holds the
/// save: the stored value is neither kept behind the user's back nor erased.
/// </summary>
public class NumberBoxFlowTests : HeadlessTest
{
    [Fact]
    public async Task APriceTypedWithTheOtherSeparator_IsNotANumber_AndThePriceIsKept()
    {
        var ct = TestContext.Current.CancellationToken;
        await RunUi(async () =>
        {
            using var culture = new CultureScope("sv-SE");
            using var host = TestHost.Create();
            var (vm, window) = await OpenAsync(host, new Book { Title = "Priced", PurchasePrice = 179m, PurchaseCurrency = "SEK" }, ct);
            window.Descendants<TabItem>().First(item => Equals(item.Header, Resources.Tab_Acquisition)).IsSelected = true;
            Ui.Pump();
            var price = window.Find<TextBox>("PurchasePrice");

            window.RetypeInto(price, "12.5");

            Assert.Equal([Resources.NumberBox_NotANumber], ErrorTexts(price));
            Assert.Equal(179m, vm.EditPurchasePrice.Value);

            window.RetypeInto(price, "12,5");

            Assert.Empty(ErrorTexts(price));
            Assert.Equal(12.5m, vm.EditPurchasePrice.Value);
            vm.HasUnsavedChanges = false;
            window.Close();
        });
    }

    [Fact]
    public async Task EveryBoxInFullDetails_GivenTextThatIsNoNumber_ShowsOnlyErrorsWordedFromTheResources()
    {
        var ct = TestContext.Current.CancellationToken;
        await RunUi(async () =>
        {
            using var culture = new CultureScope("sv-SE");
            using var host = TestHost.Create();
            var (vm, window) = await OpenAsync(host, new Book { Title = "Swept" }, ct);
            var worded = typeof(Resources).GetProperties(BindingFlags.Public | BindingFlags.Static)
                .Where(property => property.PropertyType == typeof(string))
                .Select(property => (string)property.GetValue(null)!)
                .ToHashSet(StringComparer.Ordinal);

            var refused = new List<string>();
            var raw = new List<string>();
            foreach (var tab in window.Descendants<TabItem>().ToList())
            {
                tab.IsSelected = true;
                Ui.Pump();
                foreach (var box in window.Descendants<TextBox>().Where(box => box.IsEffectivelyEnabled && !box.IsReadOnly).ToList())
                {
                    window.RetypeInto(box, "1.5x");
                    foreach (var error in ErrorTexts(box))
                        (worded.Contains(error) ? refused : raw).Add($"{tab.Header} / {box.Name}: {error}");
                }
            }

            Assert.True(raw.Count == 0, "Errors not worded from the resources: " + string.Join("; ", raw));
            Assert.Contains(refused, error => error.EndsWith(Resources.NumberBox_NotANumber, StringComparison.Ordinal));
            vm.HasUnsavedChanges = false;
            window.Close();
        });
    }

    [Theory]
    [InlineData("en-GB", "12,5")]
    [InlineData("en-US", "1,00")]
    [InlineData("de-DE", "12.50")]
    [InlineData("sv-SE", "12 50")]
    public async Task ASeparatorWhereNoThousandsFall_IsNotANumber(string cultureName, string typed)
    {
        var ct = TestContext.Current.CancellationToken;
        await RunUi(async () =>
        {
            using var culture = new CultureScope(cultureName);
            using var host = TestHost.Create();
            var (vm, window) = await OpenAsync(host, new Book { Title = "Priced" }, ct);
            SelectTab(window, Resources.Tab_Acquisition);
            var price = window.Find<TextBox>("PurchasePrice");

            window.RetypeInto(price, typed);

            Assert.Equal([Resources.NumberBox_NotANumber], ErrorTexts(price));
            vm.HasUnsavedChanges = false;
            window.Close();
        });
    }

    [Theory]
    [InlineData("en-GB", "1,234,567.5")]
    [InlineData("de-DE", "1.234.567,5")]
    [InlineData("sv-SE", "1 234 567,5")]
    [InlineData("sv-SE", "1234567,5")]
    public async Task AmountsWithOrWithoutThousandsSeparators_AreSaved(string cultureName, string typed)
    {
        var ct = TestContext.Current.CancellationToken;
        await RunUi(async () =>
        {
            using var culture = new CultureScope(cultureName);
            using var host = TestHost.Create();
            var (vm, window) = await OpenAsync(host, new Book { Title = "Priced" }, ct);
            SelectTab(window, Resources.Tab_Acquisition);

            window.RetypeInto(window.Find<TextBox>("PurchasePrice"), typed);
            await vm.SaveCommand.ExecuteAsync(null);

            Assert.Equal(1234567.5m, (await StoredAsync(host, vm, ct)).PurchasePrice);
            window.Close();
        });
    }

    [Fact]
    public async Task TextThatIsNoNumber_IsAnUnsavedChange_AndHoldsTheSave()
    {
        var ct = TestContext.Current.CancellationToken;
        await RunUi(async () =>
        {
            using var host = TestHost.Create();
            var (vm, window) = await OpenAsync(host, new Book { Title = "Paged", Pages = 321 }, ct);
            SelectTab(window, Resources.Tab_Details);
            var pages = window.Descendants<TextBox>().First(box => box.Text == "321");

            window.RetypeInto(pages, "many");

            Assert.True(vm.HasUnsavedChanges);
            Assert.False(vm.SaveCommand.CanExecute(null));

            window.RetypeInto(pages, "322");

            Assert.True(vm.SaveCommand.CanExecute(null));
            vm.HasUnsavedChanges = false;
            window.Close();
        });
    }

    [Fact]
    public async Task TextThatIsNoNumber_DoesNotStayForTheNextBook()
    {
        var ct = TestContext.Current.CancellationToken;
        await RunUi(async () =>
        {
            using var host = TestHost.Create();
            var next = await host.Resolve<IBookService>().AddBookWithContributorsAsync(new Book { Title = "Next", Pages = 321 }, [], ct);
            var (vm, window) = await OpenAsync(host, new Book { Title = "Paged", Pages = 321 }, ct);
            SelectTab(window, Resources.Tab_Details);
            var pages = window.Descendants<TextBox>().First(box => box.Text == "321");
            window.RetypeInto(pages, "many");

            Assert.True(await vm.LoadBookAsync(next.BookId));
            Ui.Pump();

            Assert.Equal("321", pages.Text);
            Assert.Empty(ErrorTexts(pages));
            vm.HasUnsavedChanges = false;
            window.Close();
        });
    }

    [Theory]
    [InlineData("spring 2021")]
    [InlineData("05/12/2024")]
    [InlineData("2024-02-30")]
    public async Task TextThatIsNoDate_HoldsTheSave_AndTheStoredDateStays(string typed)
    {
        var ct = TestContext.Current.CancellationToken;
        await RunUi(async () =>
        {
            using var culture = new CultureScope("en-GB");
            var windowService = Substitute.For<IWindowService>();
            using var host = TestHost.Create(services => services.AddSingleton(windowService));
            var (vm, window) = await OpenAsync(host, new Book { Title = "Dated", PurchaseDate = new DateTime(2021, 3, 14) }, ct);
            SelectTab(window, Resources.Tab_Acquisition);
            var date = window.Descendants<TextBox>().First(box => box.Text == "2021-03-14");

            window.RetypeInto(date, typed);
            await vm.SaveCommand.ExecuteAsync(null);

            Assert.Equal(new DateTime(2021, 3, 14), (await StoredAsync(host, vm, ct)).PurchaseDate?.Date);
            await windowService.Received(1).ShowEditorMessageAsync(
                vm, string.Format(Resources.BookEdit_SaveRefused_Values, Resources.BookEditForm_Label_PurchaseDate));
            Assert.True(vm.HasUnsavedChanges);
            Assert.False(vm.SaveCommand.CanExecute(null));
            window.Find<TextBox>("ListPrice").Focus();
            Ui.Pump();
            Assert.Equal([Resources.DateBox_NotADate], ErrorTexts(date));
            vm.HasUnsavedChanges = false;
            window.Close();
        });
    }

    [Theory]
    [InlineData("2024-12-05", "2024-12-05")]
    [InlineData(" 2024-5-1 ", "2024-05-01")]
    [InlineData("", null)]
    public async Task ADateWrittenYearFirst_OrCleared_IsSaved(string typed, string? stored)
    {
        var ct = TestContext.Current.CancellationToken;
        await RunUi(async () =>
        {
            using var host = TestHost.Create();
            var (vm, window) = await OpenAsync(host, new Book { Title = "Dated", PurchaseDate = new DateTime(2021, 3, 14) }, ct);
            SelectTab(window, Resources.Tab_Acquisition);
            var date = window.Descendants<TextBox>().First(box => box.Text == "2021-03-14");

            if (typed.Length == 0) date.Text = typed;
            else window.RetypeInto(date, typed);
            await vm.SaveCommand.ExecuteAsync(null);

            Assert.Equal(stored, (await StoredAsync(host, vm, ct)).PurchaseDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            window.Close();
        });
    }

    [Fact]
    public async Task APriceTypedAndDeleted_TakesItsDefaultCurrencyWithIt()
    {
        var ct = TestContext.Current.CancellationToken;
        await RunUi(async () =>
        {
            using var host = TestHost.Create();
            await host.Resolve<IDefaultCurrencyService>().SetAsync("SEK", ct);
            var (vm, window) = await OpenAsync(host, new Book { Title = "Unpriced" }, ct);
            SelectTab(window, Resources.Tab_Acquisition);
            var price = window.Find<TextBox>("PurchasePrice");

            window.TypeInto(price, "12");
            Assert.Equal("SEK", vm.EditPurchaseCurrency.Text);
            price.Text = string.Empty;

            Assert.Equal(string.Empty, vm.EditPurchaseCurrency.Text);
            vm.HasUnsavedChanges = false;
            window.Close();
        });
    }

    private static void SelectTab(Window window, string header)
    {
        window.Descendants<TabItem>().First(item => Equals(item.Header, header)).IsSelected = true;
        Ui.Pump();
    }

    private static async Task<Book> StoredAsync(TestHost host, FullDetailsWindowViewModel vm, CancellationToken ct) =>
        (await host.Resolve<IBookService>().GetBookByIdAsync(vm.CurrentBook!.BookId, ct))!;

    private static IReadOnlyList<string> ErrorTexts(Control control) =>
        (DataValidationErrors.GetErrors(control) ?? [])
            .Select(error => error is Exception exception ? exception.Message : error?.ToString() ?? string.Empty)
            .ToList();

    private static async Task<(FullDetailsWindowViewModel ViewModel, Window Window)> OpenAsync(
        TestHost host, Book seed, CancellationToken ct)
    {
        var book = await host.Resolve<IBookService>().AddBookWithContributorsAsync(seed, [], ct);
        var vm = host.Resolve<FullDetailsWindowViewModel>();
        Assert.True(await vm.LoadBookAsync(book.BookId));
        var window = new FullDetailsWindow { DataContext = vm };
        window.Show();
        Ui.Pump();
        Dispatcher.UIThread.RunJobs(DispatcherPriority.ApplicationIdle);
        Ui.Pump();
        return (vm, window);
    }
}
