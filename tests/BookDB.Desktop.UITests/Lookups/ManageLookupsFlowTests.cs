using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using BookDB.Desktop.Localization;
using BookDB.Desktop.Lookups;
using BookDB.Desktop.Messages;
using BookDB.Desktop.Shell;
using BookDB.Desktop.UITests.Harness;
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
/// Manage-lookups journeys. Every lookup tab wires Add/Rename/Merge/Delete to its own table, so the first test walks
/// all eight generic tabs; the second proves a merge actually reassigns a book from the merged-away publisher to the
/// target. Collections add what only they have: an order the user sets, and a default that must survive the
/// collection it named. (The Person tab, which has its own view model, is covered separately.)
/// </summary>
public class ManageLookupsFlowTests : HeadlessTest
{
    [Fact]
    public async Task EveryLookupTab_AddsRenamesMergesAndDeletes()
    {
        var ct = TestContext.Current.CancellationToken;

        var windowService = WindowServiceStub.WithNoEditorsOpen();
        windowService
            .ShowDeleteConfirmationAsync(Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<string?>())
            .Returns(true);

        await RunUi(async () =>
        {
            using var host = TestHost.Create(s => s.AddSingleton(windowService));
            var vm = host.Resolve<ManageLookupsViewModel>();
            await vm.InitializeAsync(null);
            var window = new ManageLookupsWindow { DataContext = vm };
            window.Show();
            Ui.Pump();

            var tabs = new (string Name, LookupTabViewModel Tab)[]
            {
                ("Publisher", vm.PublisherTab),
                ("Series", vm.SeriesTab),
                ("Location", vm.LocationTab),
                ("Owner", vm.OwnerTab),
                ("Language", vm.LanguageTab),
                ("Category", vm.CategoryTab),
                ("PurchasePlace", vm.PurchasePlaceTab),
                ("Collection", vm.CollectionTab),
            };

            foreach (var (name, tab) in tabs)
            {
                // Add — the reload after save reads the tab's own table, so a mis-wired tab wouldn't see its entry.
                tab.AddCommand.Execute(null);
                tab.EditName = $"{name} Alpha";
                await ((IAsyncRelayCommand)tab.SaveCommand).ExecuteAsync(null);
                var alphaId = tab.SelectedEntry!.Id;
                Assert.True(alphaId > 0, $"{name}: add did not persist");
                Assert.Contains(tab.Entries, e => e.Id == alphaId && e.Name == $"{name} Alpha");

                // Rename
                tab.SelectedEntry = tab.Entries.First(e => e.Id == alphaId);
                tab.EditName = $"{name} Renamed";
                await ((IAsyncRelayCommand)tab.SaveCommand).ExecuteAsync(null);
                Assert.Contains(tab.Entries, e => e.Id == alphaId && e.Name == $"{name} Renamed");

                // Merge Alpha into a fresh Beta.
                Assert.True(tab.SupportsMerge, $"{name}: expected merge support");
                tab.AddCommand.Execute(null);
                tab.EditName = $"{name} Beta";
                await ((IAsyncRelayCommand)tab.SaveCommand).ExecuteAsync(null);
                var betaId = tab.SelectedEntry!.Id;
                windowService
                    .ShowMergeTargetPickerAsync(Arg.Any<string>(), Arg.Any<int>(),
                        Arg.Any<IReadOnlyList<LookupEntryRow>>(), Arg.Any<Window?>())
                    .Returns(betaId);
                tab.SelectedEntry = tab.Entries.First(e => e.Id == alphaId);
                await ((IAsyncRelayCommand)tab.MergeIntoCommand!).ExecuteAsync(null);
                Assert.DoesNotContain(tab.Entries, e => e.Id == alphaId);
                Assert.Contains(tab.Entries, e => e.Id == betaId);

                // Delete the survivor.
                tab.SelectedEntry = tab.Entries.First(e => e.Id == betaId);
                await ((IAsyncRelayCommand)tab.DeleteCommand).ExecuteAsync(null);
                Assert.DoesNotContain(tab.Entries, e => e.Id == betaId);
            }

            window.Close();
        });
    }

    [Fact]
    public async Task MergingAPublisher_ReassignsItsBooksToTheTarget()
    {
        var ct = TestContext.Current.CancellationToken;

        var windowService = WindowServiceStub.WithNoEditorsOpen();

        await RunUi(async () =>
        {
            using var host = TestHost.Create(s => s.AddSingleton(windowService));
            var vm = host.Resolve<ManageLookupsViewModel>();
            await vm.InitializeAsync(null);
            var window = new ManageLookupsWindow { DataContext = vm };
            window.Show();
            Ui.Pump();

            var tab = vm.PublisherTab;

            tab.AddCommand.Execute(null);
            tab.EditName = "Penguin";
            await ((IAsyncRelayCommand)tab.SaveCommand).ExecuteAsync(null);
            var penguinId = tab.SelectedEntry!.Id;

            tab.AddCommand.Execute(null);
            tab.EditName = "Vintage";
            await ((IAsyncRelayCommand)tab.SaveCommand).ExecuteAsync(null);
            var vintageId = tab.SelectedEntry!.Id;

            var book = await host.Resolve<IBookService>()
                .AddBookAsync(new Book { Title = "Merge Subject", PublisherId = penguinId }, ct);

            windowService
                .ShowMergeTargetPickerAsync(Arg.Any<string>(), Arg.Any<int>(),
                    Arg.Any<IReadOnlyList<LookupEntryRow>>(), Arg.Any<Window?>())
                .Returns(vintageId);

            tab.SelectedEntry = tab.Entries.First(e => e.Id == penguinId);
            await ((IAsyncRelayCommand)tab.MergeIntoCommand!).ExecuteAsync(null);

            Assert.DoesNotContain(tab.Entries, e => e.Id == penguinId);
            var reread = await host.Resolve<IBookService>().GetBookByIdAsync(book.BookId, ct);
            Assert.Equal(vintageId, reread!.PublisherId);
            window.Close();
        });
    }

    [Fact]
    public async Task MovingACollection_KeepsTheNewOrderAndTellsTheMainWindow()
    {
        var ct = TestContext.Current.CancellationToken;

        await RunUi(async () =>
        {
            // Its own messenger, so the count is this window's alone.
            using var host = TestHost.Create(s =>
            {
                s.AddSingleton(WindowServiceStub.WithNoEditorsOpen());
                s.AddSingleton<IMessenger>(new WeakReferenceMessenger());
            });
            var changes = 0;
            host.Resolve<IMessenger>().Register<CollectionsChangedMessage>(this, (_, _) => changes++);
            var vm = host.Resolve<ManageLookupsViewModel>();
            await vm.InitializeAsync(null);
            var window = new ManageLookupsWindow { DataContext = vm };
            window.Show();
            Ui.Pump();

            var tab = vm.CollectionTab;
            string[] seeded = [.. tab.Entries.Select(e => e.Name)];
            Assert.Equal(3, seeded.Length);

            tab.SelectedEntry = tab.Entries[^1];
            Assert.False(tab.MoveDownCommand.CanExecute(null));
            await tab.MoveUpCommand.ExecuteAsync(null);
            await tab.MoveUpCommand.ExecuteAsync(null);

            string[] moved = [seeded[2], seeded[0], seeded[1]];
            Assert.Equal(moved, tab.Entries.Select(e => e.Name));
            Assert.Same(tab.Entries[0], tab.SelectedEntry);
            Assert.False(tab.MoveUpCommand.CanExecute(null));
            Assert.True(tab.MoveDownCommand.CanExecute(null));
            Assert.Equal(2, changes);

            var stored = await host.Resolve<ILookupService>().GetCollectionsAsync(ct);
            Assert.Equal(moved, stored.Select(c => c.Name));

            await tab.MoveDownCommand.ExecuteAsync(null);
            Assert.Equal([seeded[0], seeded[2], seeded[1]], tab.Entries.Select(e => e.Name));
            window.Close();
        });
    }

    [Fact]
    public async Task ACollectionMergedAway_HandsItsPlaceInTheSelectorToTheOneKept()
    {
        var ct = TestContext.Current.CancellationToken;
        var windowService = WindowServiceStub.WithNoEditorsOpen();

        await RunUi(async () =>
        {
            using var host = TestHost.Create(s => s.AddSingleton(windowService));
            var selector = host.Resolve<MainWindowViewModel>().CollectionSelector;
            var vm = host.Resolve<ManageLookupsViewModel>();
            await vm.InitializeAsync(null);
            var window = new ManageLookupsWindow { DataContext = vm };
            window.Show();
            Ui.Pump();

            var tab = vm.CollectionTab;
            var (source, target, other) = (tab.Entries[0].Id, tab.Entries[1].Id, tab.Entries[2].Id);
            selector.Initialize(await host.Resolve<ILookupService>().GetCollectionsAsync(ct), new HashSet<int> { source, other });

            windowService
                .ShowMergeTargetPickerAsync(Arg.Any<string>(), Arg.Any<int>(),
                    Arg.Any<IReadOnlyList<LookupEntryRow>>(), Arg.Any<Window?>())
                .Returns(target);
            tab.SelectedEntry = tab.Entries.First(e => e.Id == source);
            await ((IAsyncRelayCommand)tab.MergeIntoCommand!).ExecuteAsync(null);

            await Ui.PumpUntil(() => selector.CollectionItems.All(i => i.Id != source), ct);
            Assert.Equal(
                new[] { target, other }.Order(),
                selector.CollectionItems.Where(i => i.IsSelected).Select(i => i.Id).Order());
            window.Close();
        });
    }

    [Fact]
    public async Task RemovingTheDefaultCollection_HandsTheDefaultToTheMergeTargetOrTheFirstThatRemains()
    {
        var ct = TestContext.Current.CancellationToken;

        var windowService = WindowServiceStub.WithNoEditorsOpen();
        windowService
            .ShowDeleteConfirmationAsync(Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<string?>())
            .Returns(true);

        await RunUi(async () =>
        {
            using var host = TestHost.Create(s => s.AddSingleton(windowService));
            var settings = host.Resolve<ISettingsService>();
            var vm = host.Resolve<ManageLookupsViewModel>();
            await vm.InitializeAsync(null);
            var window = new ManageLookupsWindow { DataContext = vm };
            window.Show();
            Ui.Pump();

            var tab = vm.CollectionTab;
            var (first, second, third) = (tab.Entries[0].Id, tab.Entries[1].Id, tab.Entries[2].Id);
            await settings.SetAsync("DefaultCollectionId", first.ToString(), ct);

            // Merged away: the default follows the books to the target.
            windowService
                .ShowMergeTargetPickerAsync(Arg.Any<string>(), Arg.Any<int>(),
                    Arg.Any<IReadOnlyList<LookupEntryRow>>(), Arg.Any<Window?>())
                .Returns(third);
            tab.SelectedEntry = tab.Entries.First(e => e.Id == first);
            await ((IAsyncRelayCommand)tab.MergeIntoCommand!).ExecuteAsync(null);
            Assert.Equal(third.ToString(), await settings.GetAsync("DefaultCollectionId", ct));

            // Deleting a collection that is not the default leaves the default alone.
            tab.SelectedEntry = tab.Entries.First(e => e.Id == second);
            await ((IAsyncRelayCommand)tab.DeleteCommand).ExecuteAsync(null);
            Assert.Equal(third.ToString(), await settings.GetAsync("DefaultCollectionId", ct));

            // Deleted: the default falls to the first collection that remains.
            tab.AddCommand.Execute(null);
            tab.EditName = "Poetry";
            await ((IAsyncRelayCommand)tab.SaveCommand).ExecuteAsync(null);
            var poetry = tab.SelectedEntry!.Id;
            tab.AddCommand.Execute(null);
            tab.EditName = "Drama";
            await ((IAsyncRelayCommand)tab.SaveCommand).ExecuteAsync(null);
            tab.SelectedEntry = tab.Entries.First(e => e.Id == third);
            await ((IAsyncRelayCommand)tab.DeleteCommand).ExecuteAsync(null);
            Assert.Equal(poetry.ToString(), await settings.GetAsync("DefaultCollectionId", ct));
            window.Close();
        });
    }

    [Fact]
    public async Task APublisherInUse_ShowsItsUsage_AndCannotBeDeleted()
    {
        var ct = TestContext.Current.CancellationToken;

        var windowService = WindowServiceStub.WithNoEditorsOpen();
        windowService
            .ShowDeleteConfirmationAsync(Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<string?>())
            .Returns(true);

        await RunUi(async () =>
        {
            using var host = TestHost.Create(s => s.AddSingleton(windowService));
            var vm = host.Resolve<ManageLookupsViewModel>();
            await vm.InitializeAsync(null);
            var window = new ManageLookupsWindow { DataContext = vm };
            window.Show();
            Ui.Pump();

            var tabs = window.Find<TabControl>();
            tabs.SelectedIndex = 1; // Publisher (after Person)
            Ui.Pump();
            var tab = vm.PublisherTab;

            tab.AddCommand.Execute(null);
            tab.EditName = "Busy House";
            await ((IAsyncRelayCommand)tab.SaveCommand).ExecuteAsync(null);
            var busyId = tab.SelectedEntry!.Id;

            tab.AddCommand.Execute(null);
            tab.EditName = "Idle House";
            await ((IAsyncRelayCommand)tab.SaveCommand).ExecuteAsync(null);
            var idleId = tab.SelectedEntry!.Id;

            await host.Resolve<IBookService>()
                .AddBookAsync(new Book { Title = "Occupier", PublisherId = busyId }, ct);

            // The in-use entry reports its usage and Delete is gated off.
            tab.SelectedEntry = tab.Entries.First(e => e.Id == busyId);
            await Ui.PumpUntil(() => tab.UsedByCount == 1, ct); // usage count loads after selection
            var deleteButton = window.ButtonFor(tab.DeleteCommand);
            Assert.Contains(window.Descendants<TextBlock>(),
                t => t.IsEffectivelyVisible && t.Text == string.Format(CountedText.Pick(1, Resources.ManageLookups_UsedByBooks_One, Resources.ManageLookups_UsedByBooks_Other), 1));
            Assert.False(deleteButton.IsEffectivelyEnabled);

            // The unused entry shows zero usage and can be deleted.
            tab.SelectedEntry = tab.Entries.First(e => e.Id == idleId);
            await Ui.PumpUntil(() => tab.UsedByCount == 0, ct);
            Assert.Contains(window.Descendants<TextBlock>(),
                t => t.IsEffectivelyVisible && t.Text == string.Format(CountedText.Pick(0, Resources.ManageLookups_UsedByBooks_One, Resources.ManageLookups_UsedByBooks_Other), 0));
            Assert.True(deleteButton.IsEffectivelyEnabled);
            await ((IAsyncRelayCommand)tab.DeleteCommand).ExecuteAsync(null);
            Assert.DoesNotContain(tab.Entries, e => e.Id == idleId);
            Assert.Contains(tab.Entries, e => e.Id == busyId); // the in-use one is still there
            window.Close();
        });
    }
}
