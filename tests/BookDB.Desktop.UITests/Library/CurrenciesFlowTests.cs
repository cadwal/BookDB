using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using BookDB.Data.DbContexts;
using BookDB.Desktop.Books;
using BookDB.Desktop.Library;
using BookDB.Desktop.Localization;
using BookDB.Desktop.Messages;
using BookDB.Desktop.UITests.Harness;
using BookDB.Desktop.Windows;
using BookDB.Logic.Books;
using BookDB.Logic.Library;
using BookDB.Models.Entities;
using BookDB.Models.Results;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace BookDB.Desktop.UITests.Library;

/// <summary>
/// Maintenance ▸ Currencies over a real library: each currency listed with its books and a symbol marked, a code typed
/// into a row's box relabels that currency on its books once confirmed, a declined confirmation changes nothing, and
/// the zero prices are counted and cleared with their currencies.
/// </summary>
public class CurrenciesFlowTests : HeadlessTest
{
    [Fact]
    public async Task ACodeTypedIntoASymbolsRow_RelabelsItsBooks_OnceConfirmed()
    {
        var ct = TestContext.Current.CancellationToken;
        var windowService = Confirming(true);
        var messenger = new WeakReferenceMessenger();
        var listReloads = 0;
        messenger.Register<BookSavedMessage>(this, (_, _) => listReloads++);

        await RunUi(async () =>
        {
            using var host = TestHost.Create(s => s.AddSingleton(windowService).AddSingleton<IMessenger>(messenger));
            await host.Resolve<IDefaultCurrencyService>().SetAsync("AUD", ct);
            var dollars = await AddAsync(host, new Book
            {
                Title = "Dollars", PurchasePrice = 10m, PurchaseCurrency = "$", ListPrice = 12m, ListPriceCurrency = "$",
            }, ct);
            await AddAsync(host, new Book { Title = "Kronor", PurchasePrice = 5m, PurchaseCurrency = "SEK" }, ct);
            var (vm, window) = await OpenAsync(host, ct);

            Assert.Equal([("$", 1, false), ("SEK", 1, true)], vm.Rows.Select(row => (row.Value, row.BookCount, row.IsCode)));
            Assert.Equal([true, false], Marks(window).Select(mark => mark.IsEffectivelyVisible));
            Assert.Equal("AUD", vm.Rows[0].ChangeTo.Options[0].Code);
            var change = Buttons(window)[0];
            Assert.False(change.IsEffectivelyEnabled);

            window.TypeInto(Boxes(window)[0].Find<TextBox>(), "aud");
            Assert.True(change.IsEffectivelyEnabled);
            await ((IAsyncRelayCommand)change.Command!).ExecuteAsync(null);
            Ui.Pump();

            await windowService.Received(1).ShowDeleteConfirmationAsync(
                string.Format(Resources.Currencies_ChangeConfirm_One, "$", "AUD", 1), Resources.Currencies_Change, Resources.Common_Cancel, Resources.Maintenance_CurrenciesHeader);
            var stored = await StoredAsync(host, dollars, ct);
            Assert.Equal(("AUD", "AUD", 10m, 12m), (stored.PurchaseCurrency, stored.ListPriceCurrency, stored.PurchasePrice, stored.ListPrice));
            Assert.Equal([("AUD", 1), ("SEK", 1)], vm.Rows.Select(row => (row.Value, row.BookCount)));
            var status = vm.StatusText.Split(Environment.NewLine);
            Assert.Equal(string.Format(Resources.Currencies_Changed_One, "$", "AUD", 1), status[0]);
            Assert.StartsWith(string.Format(Resources.Maintenance_SafetyBackupSaved, string.Empty), status[1]);
            Assert.Equal(1, listReloads);
            window.Close();
        });
    }

    [Fact]
    public async Task ADeclinedConfirmation_ChangesNothing()
    {
        var ct = TestContext.Current.CancellationToken;
        var windowService = Confirming(false);

        await RunUi(async () =>
        {
            using var host = TestHost.Create(s => s.AddSingleton(windowService));
            var zero = await AddAsync(host, new Book { Title = "Zero", PurchasePrice = 0m, PurchaseCurrency = "$" }, ct);
            var (vm, window) = await OpenAsync(host, ct);

            window.TypeInto(Boxes(window)[0].Find<TextBox>(), "USD");
            await ((IAsyncRelayCommand)Buttons(window)[0].Command!).ExecuteAsync(null);
            await vm.ClearZeroPricesCommand.ExecuteAsync(null);
            Ui.Pump();

            await windowService.Received(2).ShowDeleteConfirmationAsync(Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<string?>(), Arg.Any<string?>());
            var stored = await StoredAsync(host, zero, ct);
            Assert.Equal((0m, "$"), (stored.PurchasePrice, stored.PurchaseCurrency));
            Assert.Equal(string.Empty, vm.StatusText);
            Assert.Equal(1, vm.ZeroPriceBooks);
            window.Close();
        });
    }

    [Fact]
    public async Task TheZeroPrices_AreCounted_AndClearedWithTheirCurrencies()
    {
        var ct = TestContext.Current.CancellationToken;
        var windowService = Confirming(true);

        await RunUi(async () =>
        {
            using var host = TestHost.Create(s => s.AddSingleton(windowService));
            var zero = await AddAsync(host, new Book { Title = "Zero", PurchasePrice = 0m, PurchaseCurrency = "USD" }, ct);
            var (vm, window) = await OpenAsync(host, ct);
            var clear = window.ButtonFor(vm.ClearZeroPricesCommand);

            Assert.Equal(string.Format(Resources.Currencies_ZeroPrices_One, 1), vm.ZeroPricesText);
            Assert.True(clear.IsEffectivelyEnabled);
            await ((IAsyncRelayCommand)clear.Command!).ExecuteAsync(null);
            Ui.Pump();

            await windowService.Received(1).ShowDeleteConfirmationAsync(
                string.Format(Resources.Currencies_ClearConfirm_One, 1), Resources.Currencies_ClearZeroPrices, Resources.Common_Cancel, Resources.Maintenance_CurrenciesHeader);
            var stored = await StoredAsync(host, zero, ct);
            Assert.Equal(((decimal?)null, (string?)null), (stored.PurchasePrice, stored.PurchaseCurrency));
            Assert.Equal(string.Format(Resources.Currencies_Cleared_One, 1), vm.StatusText.Split(Environment.NewLine)[0]);
            Assert.Equal(Resources.Currencies_ZeroPrices_None, vm.ZeroPricesText);
            Assert.False(clear.IsEffectivelyEnabled);
            Assert.Empty(vm.Rows);
            Assert.True(window.Descendants<TextBlock>().Single(text => text.Text == Resources.Currencies_None).IsEffectivelyVisible);
            window.Close();
        });
    }

    [Fact]
    public async Task ALibraryThatCannotBeRead_IsNotSaidToHaveNoPrices()
    {
        var ct = TestContext.Current.CancellationToken;
        var maintenance = Substitute.For<IDatabaseMaintenanceService>();
        maintenance.GetCurrenciesAsync(ct).ReturnsForAnyArgs<IReadOnlyList<LibraryCurrency>>(_ => throw new InvalidOperationException("down"));

        await RunUi(async () =>
        {
            using var host = TestHost.Create(s => s.AddSingleton(maintenance));
            var vm = host.Resolve<MaintenanceViewModel>().Currencies;
            await Ui.PumpUntil(() => vm.StatusText.Length > 0, ct);

            Assert.Equal(Resources.Currencies_ReadFailed, vm.StatusText);
            Assert.False(vm.HasNoCurrencies);
            Assert.Equal(string.Empty, vm.ZeroPricesText);
        });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AChangesResult_StaysWhenTheCurrenciesCannotBeReadAgain(bool changed)
    {
        var ct = TestContext.Current.CancellationToken;
        var maintenance = Substitute.For<IDatabaseMaintenanceService>();
        var read = true;
        maintenance.GetCurrenciesAsync(ct).ReturnsForAnyArgs<IReadOnlyList<LibraryCurrency>>(
            _ => read ? [] : throw new InvalidOperationException("down"));
        maintenance.CountZeroPricesAsync(ct).ReturnsForAnyArgs(1);
        maintenance.ClearZeroPricesAsync(ct).ReturnsForAnyArgs(_ =>
        {
            read = false;
            return new PriceChangeResult(changed, "safety-backup.db", changed ? null : "disk full", changed ? 1 : 0);
        });

        await RunUi(async () =>
        {
            using var host = TestHost.Create(s => s.AddSingleton(maintenance).AddSingleton(Confirming(true)));
            var vm = host.Resolve<MaintenanceViewModel>().Currencies;
            await vm.LoadAsync(ct);

            await vm.ClearZeroPricesCommand.ExecuteAsync(null);

            string[] result = changed
                ? [string.Format(Resources.Currencies_Cleared_One, 1)]
                : [Resources.Currencies_ChangeFailed, "disk full"];
            Assert.Equal(
                [.. result, string.Format(Resources.Maintenance_SafetyBackupSaved, "safety-backup.db"), Resources.Currencies_ReadFailed],
                vm.StatusText.Split(Environment.NewLine));
            Assert.False(vm.IsRunning);
        });
    }

    private static IWindowService Confirming(bool answer)
    {
        var windowService = WindowServiceStub.WithNoEditorsOpen();
        windowService.ShowDeleteConfirmationAsync(Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<string?>(), Arg.Any<string?>()).Returns(answer);
        return windowService;
    }

    private static async Task<int> AddAsync(TestHost host, Book book, CancellationToken ct)
    {
        await using var db = await host.Resolve<IDbContextFactory<BookDbContext>>().CreateDbContextAsync(ct);
        db.Books.Add(book);
        await db.SaveChangesAsync(ct);
        return book.BookId;
    }

    private static async Task<Book> StoredAsync(TestHost host, int bookId, CancellationToken ct)
    {
        await using var db = await host.Resolve<IDbContextFactory<BookDbContext>>().CreateDbContextAsync(ct);
        return await db.Books.AsNoTracking().SingleAsync(book => book.BookId == bookId, ct);
    }

    private static async Task<(CurrenciesViewModel ViewModel, MaintenanceDialog Window)> OpenAsync(TestHost host, CancellationToken ct)
    {
        var maintenance = host.Resolve<MaintenanceViewModel>();
        var window = new MaintenanceDialog { DataContext = maintenance };
        window.Show();
        window.Find<TabControl>().SelectedIndex = 1;
        await maintenance.Currencies.LoadAsync(ct);
        Ui.Pump();
        return (maintenance.Currencies, window);
    }

    private static CurrencyBox[] Boxes(Window window)
        => [.. window.Find<ItemsControl>("CurrencyRows").Descendants<CurrencyBox>()];

    private static Button[] Buttons(Window window)
        => [.. window.Find<ItemsControl>("CurrencyRows").Descendants<Button>()];

    private static Image[] Marks(Window window)
        => [.. window.Find<ItemsControl>("CurrencyRows").Descendants<Image>().Where(image => image.Name == "NotACodeMark")];
}
