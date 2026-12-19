using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.VisualTree;
using BookDB.Data.DbContexts;
using BookDB.Desktop.Books;
using BookDB.Desktop.Localization;
using BookDB.Desktop.UITests.Harness;
using BookDB.Logic.Books;
using BookDB.Logic.Import;
using BookDB.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BookDB.Desktop.UITests.Books;

/// <summary>
/// The Full Details window's read-only Contents tab, read from a library the checked-in Readerware fixture was
/// imported into: book 118 (title "1") has a titled volume with three chapters, each with one author, and the
/// modelled book's chapter has all four roles.
/// </summary>
public class FullDetailsContentsTests : HeadlessTest
{
    private static readonly string FixtureFolder = Path.Combine(AppContext.BaseDirectory, "TestData", "ReaderwareLoans");

    [Fact]
    public async Task AnImportedBooksVolumeAndChapters_AreShownWithTheirTitlesAndPeople()
    {
        var ct = TestContext.Current.CancellationToken;
        await RunUi(async () =>
        {
            using var host = TestHost.Create();
            var factory = host.Resolve<IDbContextFactory<BookDbContext>>();
            int collectionId;
            await using (var db = await factory.CreateDbContextAsync(ct))
                collectionId = await db.Collections.Select(collection => collection.CollectionId).FirstAsync(ct);
            var result = await host.Resolve<IImportService>().ImportAsync(FixtureFolder, collectionId, cancellationToken: ct);
            Assert.Empty(result.Messages);

            var window = await OpenAsync(host, "1");
            ShowTab(window, Resources.Tab_Contents);

            AssertShown(window, string.Format(Resources.Contents_VolumeWithTitle, 1, "111"));
            var chapters = window.Descendants<ItemsControl>()
                .Where(control => control.ItemsSource is System.Collections.Generic.IReadOnlyList<BookContentsChapterViewModel>)
                .SelectMany(control => (System.Collections.Generic.IReadOnlyList<BookContentsChapterViewModel>)control.ItemsSource!)
                .ToList();
            Assert.Equal(["1", "2", "3"], chapters.Select(chapter => chapter.Number));
            Assert.All(chapters, chapter => Assert.Equal("1", chapter.Title));
            Assert.Equal(
                new[] { "Fredrik Påhittad", "Bertil Prov", "Astrid Exempel" }
                    .Select(name => string.Format(Resources.Contents_PersonWithRole, name, Resources.ContributorRole_Author)),
                chapters.Select(chapter => chapter.People));
            foreach (var chapter in chapters)
                AssertShown(window, chapter.People);
            Assert.False(EmptyState(window).IsEffectivelyVisible);
            window.Close();

            var modelled = await OpenAsync(host, "Modelled book with every field");
            ShowTab(modelled, Resources.Tab_Contents);
            AssertShown(modelled, string.Format(Resources.Contents_VolumeWithTitle, 1, "Modelled volume"));
            AssertShown(modelled, "Modelled chapter");
            var people = modelled.Descendants<TextBlock>()
                .Single(block => block.IsEffectivelyVisible && block.Text?.Contains("Maja Modellerad") == true).Text!;
            foreach (var (name, role) in new[]
                     {
                         ("Maja Modellerad", Resources.ContributorRole_Author),
                         ("Per Redigerad", Resources.ContributorRole_Editor),
                         ("Nils Tecknad", Resources.ContributorRole_Illustrator),
                         ("Olga Översatt", Resources.ContributorRole_Translator),
                     })
                Assert.Contains(string.Format(Resources.Contents_PersonWithRole, name, role), people);
            modelled.Close();
        });
    }

    [Fact]
    public async Task ABookWithNoVolumes_ShowsTheEmptyState()
    {
        var ct = TestContext.Current.CancellationToken;
        await RunUi(async () =>
        {
            using var host = TestHost.Create();
            await host.Resolve<IBookService>().AddBookAsync(new Book { Title = "No contents" }, ct);

            var window = await OpenAsync(host, "No contents");
            ShowTab(window, Resources.Tab_Contents);

            Assert.True(EmptyState(window).IsEffectivelyVisible);
            Assert.DoesNotContain(window.Descendants<ScrollViewer>(),
                viewer => viewer.IsEffectivelyVisible && viewer.FindAncestorOfType<TabItem>()?.Header as string == Resources.Tab_Contents);
            window.Close();
        });
    }

    [Fact]
    public async Task TheDetailPane_HasNoContentsTab()
    {
        var ct = TestContext.Current.CancellationToken;
        await RunUi(async () =>
        {
            using var host = TestHost.Create();
            var book = await host.Resolve<IBookService>().AddBookAsync(new Book { Title = "In the pane" }, ct);
            var detail = host.Resolve<BookDetailViewModel>();
            var pane = new BookDetailView { DataContext = detail };
            var window = pane.Host();
            await detail.LoadBookAsync(book.BookId);
            await detail.EnterEditModeCommand.ExecuteAsync(null);
            Ui.Pump();

            var tabs = window.Descendants<TabItem>();
            Assert.Contains(tabs, item => Equals(item.Header, Resources.Tab_LoanHistory) && item.IsEffectivelyVisible);
            Assert.False(tabs.Single(item => Equals(item.Header, Resources.Tab_Contents)).IsVisible);
            window.Close();
        });
    }

    private static async Task<FullDetailsWindow> OpenAsync(TestHost host, string title)
    {
        int bookId;
        await using (var db = await host.Resolve<IDbContextFactory<BookDbContext>>().CreateDbContextAsync())
            bookId = await db.Books.Where(book => book.Title == title).Select(book => book.BookId).SingleAsync();
        var vm = host.Resolve<FullDetailsWindowViewModel>();
        Assert.True(await vm.LoadBookAsync(bookId));
        var window = new FullDetailsWindow { DataContext = vm };
        window.Show();
        Ui.Pump();
        return window;
    }

    private static void ShowTab(Window window, string header)
    {
        var tab = window.Descendants<TabItem>().Single(item => Equals(item.Header, header));
        Assert.True(tab.IsVisible);
        tab.IsSelected = true;
        Ui.Pump();
    }

    private static TextBlock EmptyState(Window window) =>
        window.Descendants<TextBlock>().Single(block => block.Text == Resources.Contents_EmptyState);

    private static void AssertShown(Window window, string text) =>
        Assert.Contains(window.Descendants<TextBlock>(), block => block.Text == text && block.IsEffectivelyVisible);
}
