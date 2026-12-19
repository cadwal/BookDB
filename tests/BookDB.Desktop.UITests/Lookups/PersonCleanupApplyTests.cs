using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using BookDB.Data.DbContexts;
using BookDB.Desktop.Localization;
using BookDB.Desktop.Lookups;
using BookDB.Desktop.Messages;
using BookDB.Desktop.UITests.Harness;
using BookDB.Logic.Lookups;
using BookDB.Models.Entities;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using Xunit;

namespace BookDB.Desktop.UITests.Lookups;

/// <summary>Applying the cleanup panel's checked proposals, over a real database.</summary>
public class PersonCleanupApplyTests : HeadlessTest
{
    private const string SquishedName = "Smith, John / Jones, Mary";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task UncheckingOnePersonOfASplit_LeavesTheWholeSplitUnapplied()
    {
        await RunUi(async () =>
        {
            using var host = TestHost.Create();
            var bookId = await SeedCreditedBookAsync(host, SquishedName);
            await SeedCreditedBookAsync(host, "by Alice.");
            var tab = CreateTab(host);
            await tab.OpenDataCleanupCommand.ExecuteAsync(null);
            var split = tab.Cleanup.CleanupProposals.Where(row => row.IsSplitRow).ToList();
            Assert.Equal(2, split.Count);

            split[1].ApplyChecked = false;
            await tab.Cleanup.ApplyCleanupCommand.ExecuteAsync(null);

            Assert.Equal([SquishedName], await CreditedAsync(host, bookId));
            // The rename beside it was still checked.
            await using var db = await host.Resolve<IDbContextFactory<BookDbContext>>().CreateDbContextAsync(Token);
            Assert.False(await db.People.AnyAsync(person => person.DisplayName == "by Alice.", Token));
        });
    }

    [Fact]
    public async Task ASplitsCheckBoxes_FollowEachOther_AndLeaveOtherRowsAlone()
    {
        await RunUi(async () =>
        {
            using var host = TestHost.Create();
            await SeedCreditedBookAsync(host, SquishedName);
            await SeedCreditedBookAsync(host, "Brown, Ann / Green, Tom");
            var tab = CreateTab(host);
            var view = new PersonTabView { DataContext = tab };
            var window = view.Host();
            try
            {
                await tab.OpenDataCleanupCommand.ExecuteAsync(null);
                Ui.Pump();
                var boxes = view.Descendants<CheckBox>()
                    .Where(box => box.DataContext is CleanupProposalRow { CurrentDisplayName: SquishedName })
                    .ToList();
                Assert.Equal(2, boxes.Count);

                boxes[0].IsChecked = false;
                Ui.Pump();
                Assert.All(boxes, box => Assert.False(box.IsChecked));
                Assert.Equal(2, tab.Cleanup.CheckedProposalCount);

                boxes[1].IsChecked = true;
                Ui.Pump();
                Assert.All(boxes, box => Assert.True(box.IsChecked));
                Assert.Equal(4, tab.Cleanup.CheckedProposalCount);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public async Task ACheckedSplit_CreditsEveryPersonInIt()
    {
        await RunUi(async () =>
        {
            using var host = TestHost.Create();
            var bookId = await SeedCreditedBookAsync(host, SquishedName);
            var tab = CreateTab(host);
            await tab.OpenDataCleanupCommand.ExecuteAsync(null);
            var proposed = tab.Cleanup.CleanupProposals.Select(row => row.ProposedDisplayName).Order().ToList();

            await tab.Cleanup.ApplyCleanupCommand.ExecuteAsync(null);

            Assert.Equal(2, proposed.Count);
            Assert.Equal(proposed, await CreditedAsync(host, bookId));
            Assert.DoesNotContain(tab.Persons, person => person.DisplayName == SquishedName);
        });
    }

    [Fact]
    public async Task ASplitThatFails_SaysSo_AndTheTabShowsWhatTheOthersChanged()
    {
        await RunUi(async () =>
        {
            using var host = TestHost.Create();
            const string heldName = "Brown, Ann / Green, Tom";
            await SeedCreditedBookAsync(host, "by Alice.");
            await SeedCreditedBookAsync(host, SquishedName);
            await SeedCreditedBookAsync(host, heldName);
            await RefuseDeletingAsync(host, heldName);
            var messenger = new StrongReferenceMessenger();
            var changes = 0;
            messenger.Register<LookupsChangedMessage>(this, (_, _) => changes++);
            var tab = CreateTab(host, messenger);
            var view = new PersonTabView { DataContext = tab };
            var window = view.Host();
            try
            {
                await tab.LoadAsync();
                await tab.OpenDataCleanupCommand.ExecuteAsync(null);

                await tab.Cleanup.ApplyCleanupCommand.ExecuteAsync(null);
                Ui.Pump();

                Assert.True(IsShown(view, Resources.ManageLookups_ErrorApplyCleanupFailed));
                Assert.Equal(1, changes);
                var listed = tab.Persons.Select(person => person.DisplayName).ToList();
                Assert.Contains(heldName, listed);
                Assert.DoesNotContain(SquishedName, listed);
                Assert.DoesNotContain("by Alice.", listed);
                Assert.All(tab.Cleanup.CleanupProposals, row => Assert.Equal(heldName, row.CurrentDisplayName));
                Assert.NotEmpty(tab.Cleanup.CleanupProposals);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public async Task AMergeThatFails_SaysSoInTheMergePanel_UntilThePanelIsLeft()
    {
        await RunUi(async () =>
        {
            using var host = TestHost.Create();
            await SeedCreditedBookAsync(host, "Jane Austen");
            await SeedCreditedBookAsync(host, "Jane Austin");
            await RefuseDeletingAsync(host, "Jane Austin");
            var tab = CreateTab(host);
            var view = new PersonTabView { DataContext = tab };
            var window = view.Host();
            try
            {
                await tab.LoadAsync();
                await tab.OpenDataCleanupCommand.ExecuteAsync(null);
                var pair = Assert.Single(tab.Cleanup.SuspectedDuplicates);
                tab.SelectDuplicatePairCommand.Execute(pair);
                await tab.SetAsCanonicalCommand.ExecuteAsync(pair.Left.DisplayName == "Jane Austen" ? "source" : "target");

                await tab.ConfirmMergeCommand.ExecuteAsync(null);
                Ui.Pump();
                Assert.True(tab.IsMergePanelVisible);
                Assert.True(IsShown(view, Resources.ManageLookups_ErrorMergeFailed));

                tab.CancelMergeCommand.Execute(null);
                Ui.Pump();
                Assert.False(IsShown(view, Resources.ManageLookups_ErrorMergeFailed));
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public async Task PeopleNotYetSaved_AreNotOfferedAsDuplicates()
    {
        await RunUi(async () =>
        {
            using var host = TestHost.Create();
            await SeedCreditedBookAsync(host, "Bo");
            var tab = CreateTab(host);
            await tab.LoadAsync();

            tab.AddCommand.Execute(null);
            tab.AddCommand.Execute(null);
            await tab.Cleanup.LoadSuspectedDuplicatesAsync();

            Assert.Empty(tab.Cleanup.SuspectedDuplicates);
        });
    }

    [Theory]
    [InlineData("by Alice.")]
    [InlineData(SquishedName)]
    public async Task AProposalEditedAndThenIgnored_StaysIgnored(string name)
    {
        await RunUi(async () =>
        {
            using var host = TestHost.Create();
            await SeedCreditedBookAsync(host, name);
            var tab = CreateTab(host);
            await tab.OpenDataCleanupCommand.ExecuteAsync(null);
            var row = tab.Cleanup.CleanupProposals[0];
            row.ProposedDisplayName = "Someone Else";
            row.SuggestedSortName = "Else, Someone";

            await tab.Cleanup.IgnoreProposalCommand.ExecuteAsync(row);

            Assert.Empty(tab.Cleanup.CleanupProposals);
            Assert.Equal(1, tab.Cleanup.IgnoredCount);
        });
    }

    [Fact]
    public async Task OpeningThePanelWithNothingToDo_SaysSo()
    {
        await RunUi(async () =>
        {
            using var host = TestHost.Create();
            var tab = CreateTab(host);
            var view = new PersonTabView { DataContext = tab };
            var window = view.Host();
            try
            {
                await tab.LoadAsync();
                await tab.OpenDataCleanupCommand.ExecuteAsync(null);
                Ui.Pump();

                Assert.True(IsShown(view, Resources.ManageLookups_NoCleanup));
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public async Task TheCleanupBadge_FollowsARenameAndADelete()
    {
        await RunUi(async () =>
        {
            using var host = TestHost.Create();
            await using (var db = await host.Resolve<IDbContextFactory<BookDbContext>>().CreateDbContextAsync(Token))
            {
                db.People.AddRange(
                    new Person { DisplayName = "by Alice.", SortName = "by Alice." },
                    new Person { DisplayName = "by Robert.", SortName = "by Robert." });
                await db.SaveChangesAsync(Token);
            }
            var windowService = WindowServiceStub.WithNoEditorsOpen();
            windowService.ShowDeleteConfirmationAsync(default!).ReturnsForAnyArgs(true);
            var tab = new PersonTabViewModel(
                host.Resolve<ILookupManagementService>(), host.Resolve<ILookupService>(), windowService, Substitute.For<IMessenger>());
            await tab.LoadAsync();
            Assert.Equal(2, tab.Cleanup.CleanupPendingCount);

            tab.SelectedPerson = tab.Persons.Single(person => person.DisplayName == "by Alice.");
            tab.EditDisplayName = "Alice";
            tab.EditSortName = "Alice";
            await tab.SaveCommand.ExecuteAsync(null);
            Assert.Equal(1, tab.Cleanup.CleanupPendingCount);

            tab.SelectedPerson = tab.Persons.Single(person => person.DisplayName == "by Robert.");
            await tab.DeleteCommand.ExecuteAsync(null);
            Assert.Equal(0, tab.Cleanup.CleanupPendingCount);
        });
    }

    private static PersonTabViewModel CreateTab(TestHost host, IMessenger? messenger = null) => new(
        host.Resolve<ILookupManagementService>(),
        host.Resolve<ILookupService>(),
        WindowServiceStub.WithNoEditorsOpen(),
        messenger ?? Substitute.For<IMessenger>());

    private static bool IsShown(PersonTabView view, string text) =>
        view.Descendants<TextBlock>().Any(block => block.Text == text && block.IsEffectivelyVisible);

    private static async Task RefuseDeletingAsync(TestHost host, string displayName)
    {
        await using var db = await host.Resolve<IDbContextFactory<BookDbContext>>().CreateDbContextAsync(Token);
        await db.Database.ExecuteSqlAsync($"CREATE TABLE HeldPerson (DisplayName TEXT)", Token);
        await db.Database.ExecuteSqlAsync($"INSERT INTO HeldPerson VALUES ({displayName})", Token);
        await db.Database.ExecuteSqlAsync(
            $"""
            CREATE TRIGGER RefuseHeldPerson BEFORE DELETE ON Person
            WHEN OLD.DisplayName IN (SELECT DisplayName FROM HeldPerson)
            BEGIN SELECT RAISE(ABORT, 'refused'); END
            """, Token);
    }

    // Written past the book service, which splits such a name itself: one is in a library from before it did.
    private static async Task<int> SeedCreditedBookAsync(TestHost host, string author)
    {
        await using var db = await host.Resolve<IDbContextFactory<BookDbContext>>().CreateDbContextAsync(Token);
        var book = new Book { Title = $"By {author}" };
        var person = new Person { DisplayName = author, SortName = author };
        db.AddRange(book, person);
        await db.SaveChangesAsync(Token);
        var authorRole = await db.ContributorRoles.FirstAsync(role => role.Code == "Author", Token);
        db.BookContributors.Add(new BookContributor
        {
            BookId = book.BookId,
            PersonId = person.PersonId,
            ContributorRoleId = authorRole.ContributorRoleId,
        });
        await db.SaveChangesAsync(Token);
        return book.BookId;
    }

    private static async Task<List<string>> CreditedAsync(TestHost host, int bookId)
    {
        await using var db = await host.Resolve<IDbContextFactory<BookDbContext>>().CreateDbContextAsync(Token);
        return (await db.BookContributors
                .Where(credit => credit.BookId == bookId)
                .Select(credit => credit.Person!.DisplayName)
                .ToListAsync(Token))
            .Order()
            .ToList();
    }
}
