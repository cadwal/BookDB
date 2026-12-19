using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using BookDB.Data.DbContexts;
using BookDB.Desktop.Localization;
using BookDB.Desktop.Lookups;
using BookDB.Desktop.UITests.Harness;
using BookDB.Logic.Lookups;
using BookDB.Models.Entities;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using Xunit;

namespace BookDB.Desktop.UITests.Lookups;

/// <summary>What the merge and cleanup panels say about the biographical details they are about to delete.</summary>
public class PersonDetailsLossTests : HeadlessTest
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task TheMergePanel_ListsWhatDiffers_OfThePersonNotKept()
    {
        await RunUi(async () =>
        {
            using var host = TestHost.Create();
            await SeedAsync(host,
                new Person { DisplayName = "Jane Austen", SortName = "Austen, Jane", BirthDate = "1775-12-16", BirthPlace = "Steventon", Website = "https://austen.example" },
                new Person { DisplayName = "Jane Austin", SortName = "Austin, Jane", BirthDate = "1775", BirthPlace = "Steventon ", Bio = "Wrote Emma." });
            var tab = CreateTab(host);
            var view = new PersonTabView { DataContext = tab };
            var window = view.Host();
            try
            {
                await tab.LoadAsync();
                var pair = Assert.Single(tab.Cleanup.SuspectedDuplicates);
                tab.SelectDuplicatePairCommand.Execute(pair);
                Ui.Pump();
                Assert.False(IsShown(view, LostHeading("Jane Austen")));
                Assert.False(IsShown(view, LostHeading("Jane Austin")));

                await tab.SetAsCanonicalCommand.ExecuteAsync(pair.Left.DisplayName == "Jane Austen" ? "source" : "target");
                Ui.Pump();
                // The birthplace is the same, and the biography fills a field the kept person lacks.
                Assert.True(IsShown(view, LostHeading("Jane Austin")));
                Assert.True(IsShown(view, "1775"));
                Assert.False(IsShown(view, "Steventon "));
                Assert.False(IsShown(view, "Wrote Emma."));

                await tab.SetAsCanonicalCommand.ExecuteAsync(pair.Left.DisplayName == "Jane Austen" ? "target" : "source");
                Ui.Pump();
                Assert.True(IsShown(view, LostHeading("Jane Austen")));
                Assert.True(IsShown(view, "1775-12-16"));
                Assert.False(IsShown(view, "1775"));
                Assert.False(IsShown(view, "https://austen.example"));
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public async Task TheCleanupPanel_NamesTheCheckedSplits_WhoseDetailsWillBeDeleted()
    {
        await RunUi(async () =>
        {
            using var host = TestHost.Create();
            const string detailed = "Smith, John / Jones, Mary";
            await SeedAsync(host,
                new Person { DisplayName = detailed, SortName = detailed, Bio = "A couple who wrote together." },
                new Person { DisplayName = "Brown, Ann / Green, Tom", SortName = "Brown", Bio = string.Empty });
            var tab = CreateTab(host);
            var view = new PersonTabView { DataContext = tab };
            var window = view.Host();
            try
            {
                await tab.OpenDataCleanupCommand.ExecuteAsync(null);
                Ui.Pump();
                var warning = string.Format(Resources.Person_Cleanup_SplitDetailsLost, detailed);
                Assert.True(IsShown(view, warning));

                tab.Cleanup.CleanupProposals.First(row => row.CurrentDisplayName == detailed).ApplyChecked = false;
                Ui.Pump();
                Assert.False(IsShown(view, warning));
            }
            finally
            {
                window.Close();
            }
        });
    }

    private static string LostHeading(string name) => string.Format(Resources.Person_Merge_DetailsLost, name);

    private static bool IsShown(PersonTabView view, string text) =>
        view.Descendants<TextBlock>().Any(block => block.Text == text && block.IsEffectivelyVisible);

    private static PersonTabViewModel CreateTab(TestHost host) => new(
        host.Resolve<ILookupManagementService>(),
        host.Resolve<ILookupService>(),
        WindowServiceStub.WithNoEditorsOpen(),
        Substitute.For<IMessenger>());

    private static async Task SeedAsync(TestHost host, params Person[] people)
    {
        await using var db = await host.Resolve<IDbContextFactory<BookDbContext>>().CreateDbContextAsync(Token);
        db.People.AddRange(people);
        await db.SaveChangesAsync(Token);
    }
}
