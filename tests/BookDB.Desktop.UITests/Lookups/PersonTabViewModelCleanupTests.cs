using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using BookDB.Data.DbContexts;
using BookDB.Desktop.Lookups;
using BookDB.Desktop.UITests.Harness;
using BookDB.Desktop.Windows;
using BookDB.Logic.Library;
using BookDB.Logic.Lookups;
using BookDB.Models.Entities;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using Xunit;

namespace BookDB.Desktop.UITests.Lookups;

/// <summary>
/// The cleanup panel's ignore flow over a real database: ignoring a proposal drops its row and bumps the ignored
/// footer, the ignored list shows it, and un-ignoring restores it on the re-scan.
/// </summary>
public class PersonTabViewModelCleanupTests : HeadlessTest
{
    [Fact]
    public async Task IgnoreThenUnignore_HidesTheRow_BumpsTheFooter_ThenRestoresIt()
    {
        var ct = TestContext.Current.CancellationToken;
        await RunUi(async () =>
        {
            using var host = TestHost.Create();
            await SeedDirtyPersonAsync(host, "by Alice.", ct);

            var vm = new PersonTabViewModel(
                host.Resolve<ILookupManagementService>(),
                host.Resolve<ILookupService>(),
                Substitute.For<IWindowService>(),
                Substitute.For<IMessenger>());

            await vm.OpenDataCleanupCommand.ExecuteAsync(null);
            var row = Assert.Single(vm.Cleanup.CleanupProposals);
            Assert.False(vm.Cleanup.HasIgnored);
            Assert.Equal(0, vm.Cleanup.IgnoredCount);

            // Ignore drops the row and bumps the footer.
            await vm.Cleanup.IgnoreProposalCommand.ExecuteAsync(row);
            Assert.Empty(vm.Cleanup.CleanupProposals);
            Assert.True(vm.Cleanup.HasIgnored);
            Assert.Equal(1, vm.Cleanup.IgnoredCount);

            // The ignored list shows the dismissed proposal against the current person name.
            await vm.Cleanup.ViewIgnoredCommand.ExecuteAsync(null);
            Assert.True(vm.IsIgnoredListVisible);
            var ignored = Assert.Single(vm.Cleanup.IgnoredProposals);
            Assert.Equal("by Alice.", ignored.PersonDisplayName);

            // Un-ignore restores the proposal on the re-scan and clears the footer.
            await vm.Cleanup.UnignoreCommand.ExecuteAsync(ignored);
            Assert.Empty(vm.Cleanup.IgnoredProposals);
            Assert.Equal(0, vm.Cleanup.IgnoredCount);
            Assert.False(vm.Cleanup.HasIgnored);
            Assert.Single(vm.Cleanup.CleanupProposals);
        });
    }

    [Fact]
    public async Task AllIgnored_CloseAndReopen_KeepsIgnoredListReachable()
    {
        var ct = TestContext.Current.CancellationToken;
        await RunUi(async () =>
        {
            using var host = TestHost.Create();
            await SeedDirtyPersonAsync(host, "by Alice.", ct);

            var vm = new PersonTabViewModel(
                host.Resolve<ILookupManagementService>(),
                host.Resolve<ILookupService>(),
                Substitute.For<IWindowService>(),
                Substitute.For<IMessenger>());

            await vm.LoadAsync();
            await vm.OpenDataCleanupCommand.ExecuteAsync(null);
            await vm.Cleanup.IgnoreProposalCommand.ExecuteAsync(Assert.Single(vm.Cleanup.CleanupProposals));
            Assert.True(vm.HasNoCleanup);
            Assert.True(vm.Cleanup.HasIgnored);

            // Close the panel and reopen it: the ignored proposal is still reachable to un-ignore.
            vm.CloseDataCleanupCommand.Execute(null);
            await vm.OpenDataCleanupCommand.ExecuteAsync(null);

            Assert.True(vm.Cleanup.HasIgnored);
            await vm.Cleanup.ViewIgnoredCommand.ExecuteAsync(null);
            Assert.NotEmpty(vm.Cleanup.IgnoredProposals);
        });
    }

    [Fact]
    public async Task DataCleanupButton_StaysEnabled_AfterOpeningSelectingAndClosing()
    {
        var ct = TestContext.Current.CancellationToken;
        await RunUi(async () =>
        {
            using var host = TestHost.Create();
            await SeedDirtyPersonAsync(host, "by Alice.", ct);

            var vm = new PersonTabViewModel(
                host.Resolve<ILookupManagementService>(),
                host.Resolve<ILookupService>(),
                Substitute.For<IWindowService>(),
                Substitute.For<IMessenger>());
            var view = new PersonTabView { DataContext = vm };
            var window = view.Host();
            try
            {
                await vm.LoadAsync();
                Ui.Pump();
                var button = view.Descendants<Button>()
                    .First(b => ReferenceEquals(b.Command, vm.OpenDataCleanupCommand));
                Assert.True(button.IsEffectivelyEnabled);

                // Open cleanup, then let another CanExecute-affecting change fire while it's open (selecting a
                // person in the always-visible list re-evaluates the command).
                await vm.OpenDataCleanupCommand.ExecuteAsync(null);
                vm.SelectedPerson = vm.FilteredPersons.First();
                Ui.Pump();

                // Closing the panel must re-enable the outer entry — otherwise the ignored list is unreachable.
                vm.CloseDataCleanupCommand.Execute(null);
                Ui.Pump();
                Assert.True(button.IsEffectivelyEnabled);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public async Task AllIgnored_FreshViewModel_KeepsIgnoredListReachable()
    {
        var ct = TestContext.Current.CancellationToken;
        await RunUi(async () =>
        {
            using var host = TestHost.Create();
            await SeedDirtyPersonAsync(host, "by Alice.", ct);

            var vm1 = new PersonTabViewModel(
                host.Resolve<ILookupManagementService>(),
                host.Resolve<ILookupService>(),
                Substitute.For<IWindowService>(),
                Substitute.For<IMessenger>());
            await vm1.LoadAsync();
            await vm1.OpenDataCleanupCommand.ExecuteAsync(null);
            await vm1.Cleanup.IgnoreProposalCommand.ExecuteAsync(Assert.Single(vm1.Cleanup.CleanupProposals));

            // A fresh view model (an app restart) opens cleanup with nothing pending — the ignored proposal
            // must still be reachable to un-ignore.
            var vm2 = new PersonTabViewModel(
                host.Resolve<ILookupManagementService>(),
                host.Resolve<ILookupService>(),
                Substitute.For<IWindowService>(),
                Substitute.For<IMessenger>());
            await vm2.LoadAsync();
            Assert.False(vm2.Cleanup.HasCleanupWork);
            await vm2.OpenDataCleanupCommand.ExecuteAsync(null);

            Assert.True(vm2.Cleanup.HasIgnored);
            await vm2.Cleanup.ViewIgnoredCommand.ExecuteAsync(null);
            Assert.NotEmpty(vm2.Cleanup.IgnoredProposals);
        });
    }

    [Fact]
    public async Task CleanupPanel_RendersProposalAndIgnoredViews_WithoutBindingErrors()
    {
        var ct = TestContext.Current.CancellationToken;
        await RunUi(async () =>
        {
            using var host = TestHost.Create();
            await SeedDirtyPersonAsync(host, "by Alice.", ct);

            var vm = new PersonTabViewModel(
                host.Resolve<ILookupManagementService>(),
                host.Resolve<ILookupService>(),
                Substitute.For<IWindowService>(),
                Substitute.For<IMessenger>());
            var view = new PersonTabView { DataContext = vm };
            var window = view.Host();
            try
            {
                await vm.OpenDataCleanupCommand.ExecuteAsync(null);
                Ui.Pump();
                // The proposals grid renders its per-row Ignore button (bound through #Root to the VM command).
                Assert.Contains(view.Descendants<Button>(), b => ReferenceEquals(b.Command, vm.Cleanup.IgnoreProposalCommand));

                await vm.Cleanup.IgnoreProposalCommand.ExecuteAsync(vm.Cleanup.CleanupProposals[0]);
                await vm.Cleanup.ViewIgnoredCommand.ExecuteAsync(null);
                Ui.Pump();
                // The ignored list renders its per-row Un-ignore button.
                Assert.Contains(view.Descendants<Button>(), b => ReferenceEquals(b.Command, vm.Cleanup.UnignoreCommand));
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public async Task LoadAsync_BadgesPendingWork_AndFoldsDuplicatesIntoCleanup()
    {
        var ct = TestContext.Current.CancellationToken;
        await RunUi(async () =>
        {
            using var host = TestHost.Create();
            await SeedDirtyPersonAsync(host, "by Alice.", ct);       // a rename proposal
            await SeedDirtyPersonAsync(host, "Jane Austen", ct);     // near-duplicate pair (distance 1)
            await SeedDirtyPersonAsync(host, "Jane Austin", ct);

            var service = host.Resolve<ILookupManagementService>();
            var vm = new PersonTabViewModel(
                service,
                host.Resolve<ILookupService>(),
                Substitute.For<IWindowService>(),
                Substitute.For<IMessenger>());

            await vm.LoadAsync();

            // The entry-point badge advertises pending work without opening the panel, and counts the
            // suspected duplicate alongside the name proposals.
            Assert.True(vm.Cleanup.HasCleanupWork);
            Assert.NotEmpty(vm.Cleanup.SuspectedDuplicates);
            var (renames, splits, _) = await service.ScanPersonNameCleanupAsync(ct);
            Assert.Equal(renames.Count + splits.Count + vm.Cleanup.SuspectedDuplicates.Count, vm.Cleanup.CleanupPendingCount);

            // Opening cleanup surfaces the duplicates in the same panel — it is not treated as "nothing to do".
            await vm.OpenDataCleanupCommand.ExecuteAsync(null);
            Assert.False(vm.HasNoCleanup);
        });
    }

    [Fact]
    public async Task IgnoreDuplicate_DropsThePair_ShowsInIgnored_ThenUnignoreRestores()
    {
        var ct = TestContext.Current.CancellationToken;
        await RunUi(async () =>
        {
            using var host = TestHost.Create();
            await SeedDirtyPersonAsync(host, "Jane Austen", ct);
            await SeedDirtyPersonAsync(host, "Jane Austin", ct); // distance 1 → suspected duplicate

            var vm = new PersonTabViewModel(
                host.Resolve<ILookupManagementService>(),
                host.Resolve<ILookupService>(),
                Substitute.For<IWindowService>(),
                Substitute.For<IMessenger>());

            await vm.LoadAsync();
            var pair = Assert.Single(vm.Cleanup.SuspectedDuplicates);

            // Ignoring the pair drops it from the suggestions and counts toward the ignored footer.
            await vm.Cleanup.IgnoreDuplicateCommand.ExecuteAsync(pair);
            Assert.Empty(vm.Cleanup.SuspectedDuplicates);
            Assert.True(vm.Cleanup.HasIgnored);
            Assert.Equal(1, vm.Cleanup.IgnoredCount);

            // It appears in the ignored list as a Duplicate; un-ignoring brings the pair back.
            await vm.Cleanup.ViewIgnoredCommand.ExecuteAsync(null);
            var ignored = Assert.Single(vm.Cleanup.IgnoredProposals);
            await vm.Cleanup.UnignoreCommand.ExecuteAsync(ignored);
            Assert.Empty(vm.Cleanup.IgnoredProposals);
            Assert.False(vm.Cleanup.HasIgnored);
            Assert.Single(vm.Cleanup.SuspectedDuplicates);
        });
    }

    [Fact]
    public async Task PeopleWhoseNamesDifferedOnlyInComposition_AreOfferedAsAPair_AfterTheTextPass()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await RunUi(async () =>
        {
            using var host = TestHost.Create();
            var composedId = await SeedPersonReturningIdAsync(host, "\u00C5sa Larsson", cancellationToken);
            var decomposedId = await SeedPersonReturningIdAsync(host, "placeholder", cancellationToken);
            // Written past SaveChanges, which would compose it, as a library from before every save did.
            var factory = host.Resolve<IDbContextFactory<BookDbContext>>();
            await using (var db = await factory.CreateDbContextAsync(cancellationToken))
                await db.People.Where(p => p.PersonId == decomposedId)
                    .ExecuteUpdateAsync(u => u.SetProperty(p => p.DisplayName, "A\u030Asa Larsson"), cancellationToken);

            await host.Resolve<TextNormalizationPass>().RunAsync(cancellationToken);
            var vm = new PersonTabViewModel(
                host.Resolve<ILookupManagementService>(),
                host.Resolve<ILookupService>(),
                Substitute.For<IWindowService>(),
                Substitute.For<IMessenger>());
            await vm.LoadAsync();

            var pair = Assert.Single(vm.Cleanup.SuspectedDuplicates);
            Assert.Equal(
                [composedId, decomposedId],
                new[] { pair.Left.PersonId, pair.Right.PersonId }.Order());
            Assert.Equal(pair.Left.DisplayName, pair.Right.DisplayName);
        });
    }

    [Fact]
    public async Task CleanupPanel_RendersDuplicateIgnore_AndMergeBecomesVisibleInView()
    {
        var ct = TestContext.Current.CancellationToken;
        await RunUi(async () =>
        {
            using var host = TestHost.Create();
            await SeedDirtyPersonAsync(host, "Jane Austen", ct);
            await SeedDirtyPersonAsync(host, "Jane Austin", ct);

            var vm = new PersonTabViewModel(
                host.Resolve<ILookupManagementService>(),
                host.Resolve<ILookupService>(),
                Substitute.For<IWindowService>(),
                Substitute.For<IMessenger>());
            var view = new PersonTabView { DataContext = vm };
            var window = view.Host();
            try
            {
                await vm.LoadAsync();
                await vm.OpenDataCleanupCommand.ExecuteAsync(null);
                Ui.Pump();

                // The duplicates section renders a per-pair Ignore button bound to the VM command.
                Assert.Contains(view.Descendants<Button>(), b => ReferenceEquals(b.Command, vm.Cleanup.IgnoreDuplicateCommand));

                // Selecting a pair swaps to the merge panel — its confirm button is actually realized and visible
                // in the control tree, i.e. the pane is not blank (the reported regression).
                vm.SelectDuplicatePairCommand.Execute(vm.Cleanup.SuspectedDuplicates[0]);
                Ui.Pump();
                var confirm = view.Descendants<Button>().First(b => ReferenceEquals(b.Command, vm.ConfirmMergeCommand));
                Assert.True(confirm.IsEffectivelyVisible);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public async Task SelectDuplicate_FromOpenCleanupPanel_ShowsMergePanel_NotBlank()
    {
        var ct = TestContext.Current.CancellationToken;
        await RunUi(async () =>
        {
            using var host = TestHost.Create();
            await SeedDirtyPersonAsync(host, "Jane Austen", ct);
            await SeedDirtyPersonAsync(host, "Jane Austin", ct);

            var vm = new PersonTabViewModel(
                host.Resolve<ILookupManagementService>(),
                host.Resolve<ILookupService>(),
                Substitute.For<IWindowService>(),
                Substitute.For<IMessenger>());

            await vm.LoadAsync();
            await vm.OpenDataCleanupCommand.ExecuteAsync(null);
            Assert.True(vm.IsCleanupPanelVisible);

            // Clicking a duplicate from inside the open cleanup panel must switch to the merge panel — not
            // leave both panels hidden (the blank-pane regression).
            vm.SelectDuplicatePairCommand.Execute(vm.Cleanup.SuspectedDuplicates[0]);
            Assert.True(vm.IsMergePanelVisible);
            Assert.False(vm.IsCleanupPanelVisible);
        });
    }

    [Fact]
    public async Task CancelMerge_FromDuplicatePair_ReturnsToCleanupPanel()
    {
        var ct = TestContext.Current.CancellationToken;
        await RunUi(async () =>
        {
            using var host = TestHost.Create();
            await SeedDirtyPersonAsync(host, "Jane Austen", ct);
            await SeedDirtyPersonAsync(host, "Jane Austin", ct);

            var vm = new PersonTabViewModel(
                host.Resolve<ILookupManagementService>(),
                host.Resolve<ILookupService>(),
                Substitute.For<IWindowService>(),
                Substitute.For<IMessenger>());

            await vm.LoadAsync();
            await vm.OpenDataCleanupCommand.ExecuteAsync(null);
            vm.SelectDuplicatePairCommand.Execute(vm.Cleanup.SuspectedDuplicates[0]);
            Assert.True(vm.IsMergePanelVisible);

            // Aborting a duplicate fix launched from cleanup returns to that panel — not the person list.
            vm.CancelMergeCommand.Execute(null);
            Assert.False(vm.IsMergePanelVisible);
            Assert.True(vm.IsCleanupProposalsVisible);
            Assert.NotEmpty(vm.Cleanup.SuspectedDuplicates);
        });
    }

    [Fact]
    public async Task DuplicateIgnore_PersistsForAFreshViewModel()
    {
        var ct = TestContext.Current.CancellationToken;
        await RunUi(async () =>
        {
            using var host = TestHost.Create();
            await SeedDirtyPersonAsync(host, "Jane Austen", ct);
            await SeedDirtyPersonAsync(host, "Jane Austin", ct);

            var vm1 = new PersonTabViewModel(
                host.Resolve<ILookupManagementService>(),
                host.Resolve<ILookupService>(),
                Substitute.For<IWindowService>(),
                Substitute.For<IMessenger>());
            await vm1.LoadAsync();
            await vm1.Cleanup.IgnoreDuplicateCommand.ExecuteAsync(Assert.Single(vm1.Cleanup.SuspectedDuplicates));
            Assert.Empty(vm1.Cleanup.SuspectedDuplicates);

            // A fresh view model over the same database (an app restart) still suppresses the ignored pair.
            var vm2 = new PersonTabViewModel(
                host.Resolve<ILookupManagementService>(),
                host.Resolve<ILookupService>(),
                Substitute.For<IWindowService>(),
                Substitute.For<IMessenger>());
            await vm2.LoadAsync();
            Assert.Empty(vm2.Cleanup.SuspectedDuplicates);
            Assert.Equal(1, vm2.Cleanup.DuplicateIgnoredCount);
        });
    }

    [Fact]
    public async Task DuplicateIgnore_ResurfacesWhenAPersonInThePairIsRenamed()
    {
        var ct = TestContext.Current.CancellationToken;
        await RunUi(async () =>
        {
            using var host = TestHost.Create();
            await SeedDirtyPersonAsync(host, "Jane Austen", ct);
            var austinId = await SeedPersonReturningIdAsync(host, "Jane Austin", ct);

            var vm = new PersonTabViewModel(
                host.Resolve<ILookupManagementService>(),
                host.Resolve<ILookupService>(),
                Substitute.For<IWindowService>(),
                Substitute.For<IMessenger>());
            await vm.LoadAsync();
            await vm.Cleanup.IgnoreDuplicateCommand.ExecuteAsync(Assert.Single(vm.Cleanup.SuspectedDuplicates));
            Assert.Empty(vm.Cleanup.SuspectedDuplicates);

            // Renaming a person in the pair changes the ignore fingerprint, so the (still-similar) pair resurfaces.
            await RenamePersonAsync(host, austinId, "Jane Auston", ct);
            await vm.LoadAsync();
            Assert.Single(vm.Cleanup.SuspectedDuplicates);
            Assert.Equal(0, vm.Cleanup.DuplicateIgnoredCount);
        });
    }

    [Fact]
    public async Task DuplicateIgnore_DoesNotSuppressADistinctPairThatSharesADisplayName()
    {
        var ct = TestContext.Current.CancellationToken;
        await RunUi(async () =>
        {
            using var host = TestHost.Create();
            // Two distinct people who happen to share a display name, both near-matching "Jane Austen".
            // The ignore fingerprint keys on the other person's id, so dismissing one pair must not alias
            // onto the other (name alone can't tell them apart).
            await SeedDirtyPersonAsync(host, "Jane Austen", ct);
            await SeedDirtyPersonAsync(host, "Jane Austin", ct);
            await SeedDirtyPersonAsync(host, "Jane Austin", ct);

            var vm = new PersonTabViewModel(
                host.Resolve<ILookupManagementService>(),
                host.Resolve<ILookupService>(),
                Substitute.For<IWindowService>(),
                Substitute.For<IMessenger>());
            await vm.LoadAsync();
            // Each Austin with Austen, and the two Austins with each other.
            Assert.Equal(3, vm.Cleanup.SuspectedDuplicates.Count);

            await vm.Cleanup.IgnoreDuplicateCommand.ExecuteAsync(vm.Cleanup.SuspectedDuplicates[0]);

            // The other, genuinely distinct pairs stay surfaced; exactly one is suppressed.
            Assert.Equal(2, vm.Cleanup.SuspectedDuplicates.Count);
            Assert.Equal(1, vm.Cleanup.DuplicateIgnoredCount);
        });
    }

    private static async Task SeedDirtyPersonAsync(TestHost host, string displayName, CancellationToken ct)
    {
        var factory = host.Resolve<IDbContextFactory<BookDbContext>>();
        await using var db = await factory.CreateDbContextAsync(ct);
        db.People.Add(new Person { DisplayName = displayName, SortName = displayName });
        await db.SaveChangesAsync(ct);
    }

    private static async Task<int> SeedPersonReturningIdAsync(TestHost host, string displayName, CancellationToken ct)
    {
        var factory = host.Resolve<IDbContextFactory<BookDbContext>>();
        await using var db = await factory.CreateDbContextAsync(ct);
        var person = new Person { DisplayName = displayName, SortName = displayName };
        db.People.Add(person);
        await db.SaveChangesAsync(ct);
        return person.PersonId;
    }

    private static async Task RenamePersonAsync(TestHost host, int personId, string newName, CancellationToken ct)
    {
        var factory = host.Resolve<IDbContextFactory<BookDbContext>>();
        await using var db = await factory.CreateDbContextAsync(ct);
        // The context factory defaults to NoTracking, so opt in explicitly or the update won't persist.
        var person = await db.People.AsTracking().FirstAsync(p => p.PersonId == personId, ct);
        person.DisplayName = newName;
        person.SortName = newName;
        await db.SaveChangesAsync(ct);
    }
}
