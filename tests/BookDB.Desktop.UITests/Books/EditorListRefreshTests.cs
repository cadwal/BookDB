using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using BookDB.Data.Interfaces;
using BookDB.Desktop.Books;
using BookDB.Desktop.Localization;
using BookDB.Desktop.Messages;
using BookDB.Desktop.Shell;
using BookDB.Desktop.UITests.Harness;
using BookDB.Desktop.Windows;
using BookDB.Logic.Books;
using BookDB.Logic.Library;
using BookDB.Logic.Lookups;
using BookDB.Models.Entities;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;
using Location = BookDB.Models.Entities.Location;

namespace BookDB.Desktop.UITests.Books;

/// <summary>
/// What is open while the library changes around it: the editor's lists, the filter and the bulk edit's values follow
/// the change without losing or mixing up a choice, and a change that fails is told where it was made.
/// </summary>
public class EditorListRefreshTests : HeadlessTest
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static TestHost NewHost(System.Action<IServiceCollection>? configure = null) => TestHost.Create(services =>
    {
        services.AddSingleton<IMessenger>(new WeakReferenceMessenger());
        configure?.Invoke(services);
    });

    [Fact]
    public async Task AListChangedInManageLookups_LeavesTheBooksPurchasePlaceChosen()
    {
        await RunUi(async () =>
        {
            using var host = NewHost();
            var bookId = await EditSample.SeedAsync(host, Token);
            var viewModel = host.Resolve<FullDetailsWindowViewModel>();
            Assert.True(await viewModel.LoadBookAsync(bookId));
            var window = new FullDetailsWindow { DataContext = viewModel };
            window.Show();
            Ui.Pump();
            var box = PurchasePlaceBox(window, viewModel);
            var chosen = viewModel.EditPurchasePlaceId;
            Assert.NotNull(chosen);
            Assert.Equal(chosen, box.SelectedValue);
            viewModel.HasUnsavedChanges = false;

            await host.Resolve<ILookupService>().AddAsync(new PurchasePlace { Name = "A new shop" }, Token);
            host.Resolve<IMessenger>().Send(new LookupsChangedMessage());
            await Ui.PumpUntil(() => viewModel.PurchasePlaces.Any(place => place.Name == "A new shop"), Token);

            Assert.Equal(chosen, viewModel.EditPurchasePlaceId);
            Assert.Equal(chosen, box.SelectedValue);
            Assert.False(viewModel.HasUnsavedChanges);

            window.Close();
        });
    }

    [Fact]
    public async Task APurchasePlaceChosenWhileManageLookupsReloadsTheList_IsKept()
    {
        await RunUi(async () =>
        {
            HeldPurchasePlaces? lookups = null;
            using var host = NewHost(services => services
                .AddSingleton<LookupService>()
                .AddSingleton<ISettingsService>(provider => provider.GetRequiredService<LookupService>())
                .AddSingleton<ILookupService>(provider => lookups = new HeldPurchasePlaces(provider.GetRequiredService<LookupService>())));
            var bookId = await EditSample.SeedAsync(host, Token);
            var viewModel = host.Resolve<FullDetailsWindowViewModel>();
            Assert.True(await viewModel.LoadBookAsync(bookId));
            var window = new FullDetailsWindow { DataContext = viewModel };
            window.Show();
            Ui.Pump();
            var box = PurchasePlaceBox(window, viewModel);
            var other = viewModel.PurchasePlaces.First(place => place.PurchasePlaceId != viewModel.EditPurchasePlaceId);
            var listBefore = viewModel.PurchasePlaces.First();
            viewModel.HasUnsavedChanges = false;

            lookups!.Hold();
            host.Resolve<IMessenger>().Send(new LookupsChangedMessage());
            await Ui.PumpUntil(() => lookups.IsHolding, Token);
            box.SelectedItem = other;
            Ui.Pump();
            Assert.True(viewModel.HasUnsavedChanges);
            lookups.Release();
            await Ui.PumpUntil(() => !ReferenceEquals(viewModel.PurchasePlaces.FirstOrDefault(), listBefore), Token);
            Ui.Pump();

            Assert.Equal(other.PurchasePlaceId, viewModel.EditPurchasePlaceId);
            Assert.Equal(other.PurchasePlaceId, box.SelectedValue);
            Assert.True(viewModel.HasUnsavedChanges);

            viewModel.HasUnsavedChanges = false;
            window.Close();
        });
    }

    [Fact]
    public async Task ThePanelsNextBook_KeepsItsPurchasePlace_WhenTheListArrivesAfterItsEditOpened()
    {
        await RunUi(async () =>
        {
            HeldPurchasePlaces? lookups = null;
            using var host = NewHost(services => services
                .AddSingleton<LookupService>()
                .AddSingleton<ISettingsService>(provider => provider.GetRequiredService<LookupService>())
                .AddSingleton<ILookupService>(provider => lookups = new HeldPurchasePlaces(provider.GetRequiredService<LookupService>())));
            var firstBookId = await EditSample.SeedAsync(host, Token);
            var books = host.Resolve<IBookService>();
            var firstPlace = (await books.GetBookByIdAsync(firstBookId, Token))!.PurchasePlaceId;
            var secondPlace = (await host.Resolve<ILookupService>().GetAllAsync<PurchasePlace>(Token))
                .First(place => place.PurchasePlaceId != firstPlace).PurchasePlaceId;
            var secondBook = await books.AddBookAsync(new Book { Title = "Second", PurchasePlaceId = secondPlace }, Token);
            var detail = host.Resolve<BookDetailViewModel>();
            var detailWindow = new BookDetailView { DataContext = detail }.Host();
            await detail.LoadBookAsync(firstBookId);
            await detail.EnterEditModeCommand.ExecuteAsync(null);

            lookups!.Hold();
            host.Resolve<IMessenger>().Send(new LookupsChangedMessage());
            await Ui.PumpUntil(() => lookups.IsHolding, Token);
            await detail.CancelEditCommand.ExecuteAsync(null);
            await detail.LoadBookAsync(secondBook.BookId);
            await detail.EnterEditModeCommand.ExecuteAsync(null);
            Assert.Equal(secondPlace, detail.EditPurchasePlaceId);
            var listBefore = detail.PurchasePlaces.First();
            lookups.Release();
            await Ui.PumpUntil(() => !ReferenceEquals(detail.PurchasePlaces.FirstOrDefault(), listBefore), Token);
            Ui.Pump();

            Assert.Equal(secondPlace, detail.EditPurchasePlaceId);
            Assert.False(detail.HasUnsavedChanges);
            detail.EditTitle = "Second, edited";
            await detail.SaveCommand.ExecuteAsync(null);
            Assert.Equal(secondPlace, (await books.GetBookByIdAsync(secondBook.BookId, Token))!.PurchasePlaceId);

            detailWindow.Close();
        });
    }

    [Fact]
    public async Task AListThatCannotBeReadAfterManageLookups_ReportsALostConnection()
    {
        await RunUi(async () =>
        {
            HeldPurchasePlaces? lookups = null;
            var monitor = Substitute.For<IConnectionHealthMonitor>();
            var classifier = Substitute.For<IConnectionFailureClassifier>();
            classifier.IsConnectionLoss(Arg.Any<System.Exception>()).Returns(true);
            using var host = NewHost(services => services
                .AddSingleton(monitor)
                .AddSingleton(classifier)
                .AddSingleton<LookupService>()
                .AddSingleton<ISettingsService>(provider => provider.GetRequiredService<LookupService>())
                .AddSingleton<ILookupService>(provider => lookups = new HeldPurchasePlaces(provider.GetRequiredService<LookupService>())));
            var bookId = await EditSample.SeedAsync(host, Token);
            var viewModel = host.Resolve<FullDetailsWindowViewModel>();
            Assert.True(await viewModel.LoadBookAsync(bookId));
            monitor.ClearReceivedCalls();

            lookups!.FailNext();
            host.Resolve<IMessenger>().Send(new LookupsChangedMessage());
            await Ui.PumpUntil(() => monitor.ReceivedCalls().Any(), Token);

            monitor.Received(1).ReportConnectionFailure();
        });
    }

    [Fact]
    public async Task ABulkEditOfManyBooks_ReloadsTheFilterOnce()
    {
        await RunUi(async () =>
        {
            var search = Substitute.For<IBookSearchService>();
            search.GetFacetCountsAsync(default!, default!, Token).ReturnsForAnyArgs(Task.FromResult<IReadOnlyList<FacetCount>>([]));
            using var host = NewHost(services => services.AddSingleton(search));
            var filter = host.Resolve<FilterPanelViewModel>();
            Ui.Pump();
            search.ClearReceivedCalls();

            foreach (var bookId in Enumerable.Range(1, 20))
                host.Resolve<IMessenger>().Send(new BookSavedMessage(bookId));
            await Ui.PumpUntil(() => search.ReceivedCalls().Count() >= filter.FacetGroups.Count, Token);
            Ui.Pump();

            Assert.Equal(filter.FacetGroups.Count, search.ReceivedCalls().Count());
        });
    }

    [Fact]
    public async Task ABulkEditThatFails_SaysSo_AndStaysOpen()
    {
        await RunUi(async () =>
        {
            var windows = WindowServiceStub.WithNoEditorsOpen();
            var books = Substitute.For<IBookService>();
            books.BulkSetStatusAsync(default!, default, default).ReturnsForAnyArgs(
                Task.FromException(new System.InvalidOperationException("disk full")));
            using var host = NewHost(services => services.AddSingleton(windows).AddSingleton(books));
            var bulkEdit = host.Resolve<BulkEditViewModel>();
            var closed = false;
            bulkEdit.CloseDialog = _ => closed = true;
            await bulkEdit.InitializeAsync([1]);
            bulkEdit.SelectedField = bulkEdit.EditableFields.Single(option => option.Field == BulkEditField.Status);
            Ui.Pump();
            bulkEdit.SelectedValue = new LookupItem(1, "Read");

            await bulkEdit.ApplyCommand.ExecuteAsync(null);

            Assert.False(closed);
            await windows.ReceivedWithAnyArgs(1).ShowInfoAsync(default!, default);
        });
    }

    [Fact]
    public async Task ASaveThatFailsInFullDetails_SaysSoInFrontOfThatWindow()
    {
        await RunUi(async () =>
        {
            FullDetailsWindowViewModel? viewModel = null;
            using var host = NewHost(services => services.AddTransient(provider =>
                viewModel = ActivatorUtilities.CreateInstance<FullDetailsWindowViewModel>(provider)));
            host.Resolve<MainWindow>().Show();
            var books = host.Resolve<IBookService>();
            await books.AddBookAsync(new Book { Title = "Emma", Isbn = "9780306406157" }, Token);
            var book = await books.AddBookAsync(new Book { Title = "Dune" }, Token);
            var opened = new List<Window>();
            using var listening = Window.WindowOpenedEvent.AddClassHandler<Window>((window, _) => opened.Add(window));
            await host.Resolve<IWindowService>().OpenFullDetailsWindowAsync(book.BookId);
            Ui.Pump();
            viewModel!.EditIsbn = "9780306406157";

            var save = viewModel.SaveCommand.ExecuteAsync(null);
            await Ui.PumpUntil(() => opened.OfType<MessageDialog>().Any(), Token);

            var message = opened.OfType<MessageDialog>().Single();
            Assert.Same(opened.OfType<FullDetailsWindow>().Single(), message.Owner);
            Assert.Contains(message.Descendants<TextBlock>(),
                block => block.Text == string.Format(Resources.BookEdit_SaveFailed_DuplicateIsbn, "9780306406157"));
            message.Close();
            await save;
            viewModel.HasUnsavedChanges = false;
            host.Resolve<IWindowService>().CloseAllSecondaryWindows();
            host.Resolve<MainWindow>().Close();
        });
    }

    [Fact]
    public async Task ABulkEditsSlowerOlderList_DoesNotJoinTheNewerOne()
    {
        await RunUi(async () =>
        {
            var statuses = new TaskCompletionSource<IReadOnlyList<Status>>();
            var lookups = Substitute.For<ILookupService>();
            lookups.GetAllAsync<Status>(Arg.Any<CancellationToken>()).Returns(statuses.Task);
            lookups.GetAllAsync<Location>(Arg.Any<CancellationToken>()).Returns([new Location { LocationId = 1, Name = "Shelf" }]);
            using var host = NewHost(services => services.AddSingleton(lookups));
            var bulkEdit = host.Resolve<BulkEditViewModel>();
            await bulkEdit.InitializeAsync([1]);

            bulkEdit.SelectedField = bulkEdit.EditableFields.Single(option => option.Field == BulkEditField.Status);
            Ui.Pump();
            bulkEdit.SelectedField = bulkEdit.EditableFields.Single(option => option.Field == BulkEditField.Location);
            Ui.Pump();
            statuses.SetResult([new Status { StatusId = 1, Name = "Read" }]);
            await Task.Yield();
            Ui.Pump();

            Assert.Equal(["Shelf"], bulkEdit.Values.Select(value => value.Name));
        });
    }

    private static ComboBox PurchasePlaceBox(FullDetailsWindow window, FullDetailsWindowViewModel viewModel)
    {
        var tabs = window.Descendants<TabControl>().First();
        for (var index = 0; index < tabs.ItemCount; index++)
        {
            tabs.SelectedIndex = index;
            Ui.Pump();
            var box = window.Descendants<ComboBox>().FirstOrDefault(combo => ReferenceEquals(combo.ItemsSource, viewModel.PurchasePlaces));
            if (box is not null)
                return box;
        }
        throw new Xunit.Sdk.XunitException("No combo box shows the purchase places.");
    }

    /// <summary>The library's lookups, with the purchase places' read held open on request.</summary>
    private sealed class HeldPurchasePlaces(ILookupService library) : ILookupService
    {
        private readonly TaskCompletionSource _released = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private bool _holdNext;
        private bool _failNext;

        public bool IsHolding { get; private set; }

        /// <summary>Holds the next read of the purchase places until <see cref="Release"/>; the reads after it pass.</summary>
        public void Hold() => _holdNext = true;

        public void Release() => _released.SetResult();

        public void FailNext() => _failNext = true;

        public async Task<IReadOnlyList<T>> GetAllAsync<T>(CancellationToken cancellationToken = default) where T : class
        {
            if (typeof(T) == typeof(PurchasePlace) && _failNext)
            {
                _failNext = false;
                throw new System.InvalidOperationException("connection lost");
            }
            if (typeof(T) == typeof(PurchasePlace) && _holdNext)
            {
                _holdNext = false;
                IsHolding = true;
                await _released.Task;
            }
            return await library.GetAllAsync<T>(cancellationToken);
        }

        public Task<T> AddAsync<T>(T entity, CancellationToken cancellationToken = default) where T : class
            => library.AddAsync(entity, cancellationToken);

        public Task DeleteAsync<T>(T entity, CancellationToken cancellationToken = default) where T : class
            => library.DeleteAsync(entity, cancellationToken);

        public Task UpdateAsync<T>(T entity, CancellationToken cancellationToken = default) where T : class
            => library.UpdateAsync(entity, cancellationToken);

        public Task<IReadOnlyList<Category>> GetCategoriesAsync(CancellationToken cancellationToken = default)
            => library.GetCategoriesAsync(cancellationToken);

        public Task<IReadOnlyList<Collection>> GetCollectionsAsync(CancellationToken cancellationToken = default)
            => library.GetCollectionsAsync(cancellationToken);

        public Task<ContributorRole?> GetContributorRoleByCodeAsync(string code, CancellationToken cancellationToken = default)
            => library.GetContributorRoleByCodeAsync(code, cancellationToken);

        public Task<IReadOnlyList<ContributorRole>> GetContributorRolesAsync(CancellationToken cancellationToken = default)
            => library.GetContributorRolesAsync(cancellationToken);
    }
}
