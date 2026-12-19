using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Platform;
using BookDB.Data.Interfaces;
using BookDB.Desktop.Library;
using BookDB.Desktop.Localization;
using BookDB.Desktop.Shell;
using BookDB.Desktop.UITests.Harness;
using BookDB.Desktop.Windows;
using BookDB.Logic.Library;
using BookDB.Models.Configuration;
using BookDB.Models.Interfaces;
using BookDB.Models.Results;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace BookDB.Desktop.UITests.Library;

/// <summary>
/// The Maintenance dialog's tabs work on one library, so one action runs at a time across them, from the question it
/// asks to its result, and the dialog stays open until it ends.
/// </summary>
public class MaintenanceOneAtATimeTests : HeadlessTest
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ACheck_HoldsTheOtherTabs()
    {
        var finish = new TaskCompletionSource<MaintenanceCheckResult>();
        var maintenance = LibraryWithADollarPrice();
        maintenance.CheckIntegrityAsync(Token).ReturnsForAnyArgs(finish.Task);

        await RunUi(async () =>
        {
            using var host = CreateHost(maintenance, WindowServiceStub.WithNoEditorsOpen());
            var (viewModel, window) = await OpenReadyAsync(host);
            AssertOffered(viewModel, true);

            var running = viewModel.RunCheckCommand.ExecuteAsync(null);
            AssertOffered(viewModel, false);

            finish.SetResult(new MaintenanceCheckResult(MaintenanceCheckStatus.Ok, [], []));
            await running;
            AssertOffered(viewModel, true);
            window.Close();
        });
    }

    [Fact]
    public async Task AMove_HoldsTheOtherTabs_FromTheFolderItAsksFor()
    {
        var folder = new TaskCompletionSource<string?>();
        var picker = Substitute.For<IFilePickerService>();
        picker.PickFolderAsync(default!).ReturnsForAnyArgs(folder.Task);

        await RunUi(async () =>
        {
            using var host = CreateHost(LibraryWithADollarPrice(), WindowServiceStub.WithNoEditorsOpen(), picker);
            var (viewModel, window) = await OpenReadyAsync(host);

            var running = viewModel.MoveLibrary.MoveCommand.ExecuteAsync(null);
            AssertOffered(viewModel, false);

            folder.SetResult(null);
            await running;
            AssertOffered(viewModel, true);
            window.Close();
        });
    }

    [Fact]
    public async Task APriceChange_HoldsTheOtherTabs_AndTheDialogOpen_FromItsQuestionToItsResult()
    {
        var answer = new TaskCompletionSource<bool?>();
        var windowService = WindowServiceStub.WithNoEditorsOpen();
        windowService.ShowDeleteConfirmationAsync(default!).ReturnsForAnyArgs(answer.Task);
        var finish = new TaskCompletionSource<PriceChangeResult>();
        var maintenance = LibraryWithADollarPrice();
        maintenance.RelabelCurrencyAsync(default!, default!, Token).ReturnsForAnyArgs(finish.Task);

        await RunUi(async () =>
        {
            using var host = CreateHost(maintenance, windowService);
            var (viewModel, window) = await OpenReadyAsync(host);
            var close = window.ButtonFor(viewModel.CloseCommand);

            var running = viewModel.Currencies.Rows[0].ChangeCommand.ExecuteAsync(null);
            AssertOffered(viewModel, false);

            answer.SetResult(true);
            Ui.Pump();
            AssertOffered(viewModel, false);
            Assert.False(close.IsEffectivelyEnabled);
            CloseFromTheTitleBar(window);
            Assert.True(window.IsVisible);

            finish.SetResult(new PriceChangeResult(true, "safety-backup.db", null, 1));
            await running;
            Ui.Pump();
            Assert.Contains("safety-backup.db", viewModel.Currencies.StatusText);
            Assert.True(close.IsEffectivelyEnabled);
            CloseFromTheTitleBar(window);
            Assert.False(window.IsVisible);
        });
    }

    [Fact]
    public async Task AQuestionAskedInTheDialog_IsTheDialogsOwn_UnderTheTabsName()
    {
        await RunUi(async () =>
        {
            using var host = TestHost.Create(services => services.AddSingleton(LibraryWithADollarPrice()));
            var main = host.Resolve<MainWindow>();
            await ((MainWindowViewModel)main.DataContext!).InitializeAsync(Token);
            main.Show();
            Ui.Pump();
            var shown = host.Resolve<IWindowService>().ShowMaintenanceDialogAsync();
            Ui.Pump();
            var window = main.OwnedWindows.OfType<MaintenanceDialog>().Single();
            var viewModel = (MaintenanceViewModel)window.DataContext!;
            viewModel.Currencies.Rows[0].ChangeTo.Text = "USD";

            var running = viewModel.Currencies.Rows[0].ChangeCommand.ExecuteAsync(null);
            Ui.Pump();

            var question = Assert.Single(window.OwnedWindows.OfType<MessageDialog>());
            Assert.Equal(Resources.Maintenance_CurrenciesHeader, question.Title);
            question.Close();
            await running;
            window.Close();
            await shown;
            main.Close();
        });
    }

    private static IDatabaseMaintenanceService LibraryWithADollarPrice()
    {
        var maintenance = Substitute.For<IDatabaseMaintenanceService>();
        maintenance.GetCurrenciesAsync(Token).ReturnsForAnyArgs([new LibraryCurrency("$", 1, false)]);
        maintenance.CountZeroPricesAsync(Token).ReturnsForAnyArgs(1);
        return maintenance;
    }

    private static TestHost CreateHost(
        IDatabaseMaintenanceService maintenance, IWindowService windowService, IFilePickerService? picker = null)
    {
        var prober = Substitute.For<IPostgresConnectionProber>();
        prober.ProbeAsync(Arg.Any<PostgresOptions>(), Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(ConnectionProbeResult.Succeeded("16.2", 0));
        return TestHost.Create(services => services
            .AddSingleton(maintenance)
            .AddSingleton(windowService)
            .AddSingleton(prober)
            .AddSingleton(picker ?? Substitute.For<IFilePickerService>()));
    }

    /// <summary>Opens the dialog with every tab's action ready to start.</summary>
    private static async Task<(MaintenanceViewModel ViewModel, MaintenanceDialog Window)> OpenReadyAsync(TestHost host)
    {
        var viewModel = host.Resolve<MaintenanceViewModel>();
        var window = new MaintenanceDialog { DataContext = viewModel };
        window.Show();
        Ui.Pump();
        viewModel.Currencies.Rows[0].ChangeTo.Text = "USD";
        viewModel.MoveLibrary.Host = "db.test.local";
        viewModel.MoveLibrary.Username = "bookuser";
        viewModel.MoveLibrary.Password = "typed-secret";
        await viewModel.MoveLibrary.CheckTargetCommand.ExecuteAsync(null);
        return (viewModel, window);
    }

    private static void AssertOffered(MaintenanceViewModel viewModel, bool offered)
    {
        var commands = new Dictionary<string, System.Windows.Input.ICommand>
        {
            ["check"] = viewModel.RunCheckCommand,
            ["repair"] = viewModel.OptimizeAndRepairCommand,
            ["normalize"] = viewModel.NormalizeTextCommand,
            ["change"] = viewModel.Currencies.Rows[0].ChangeCommand,
            ["clear"] = viewModel.Currencies.ClearZeroPricesCommand,
            ["move"] = viewModel.MoveLibrary.MoveCommand,
        };
        Assert.Equal(
            offered ? commands.Keys.ToList() : [],
            commands.Where(command => command.Value.CanExecute(null)).Select(command => command.Key));
    }

    /// <summary>Closes as the window system does for the title bar's X, which <c>Window.Close</c> does not.</summary>
    private static void CloseFromTheTitleBar(Window window)
    {
        // Avalonia keeps both members internal.
        const BindingFlags anyInstance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        var platformWindow = (IDisposable)typeof(TopLevel).GetProperty("PlatformImpl", anyInstance)!.GetValue(window)!;
        var closing = (Func<WindowCloseReason, bool>)typeof(IWindowImpl).GetProperty("Closing", anyInstance)!.GetValue(platformWindow)!;
        var refused = closing(WindowCloseReason.WindowClosing);
        if (!refused)
            platformWindow.Dispose();
        Ui.Pump();
    }
}
