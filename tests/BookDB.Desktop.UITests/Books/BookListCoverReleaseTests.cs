using System;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.VisualTree;
using BookDB.Desktop.Books;
using BookDB.Desktop.UITests.Harness;
using BookDB.Logic.Books;
using Xunit;

namespace BookDB.Desktop.UITests.Books;

/// <summary>
/// The book list lets go of a row's covers before it disposes them: a search that reloads the list while a cover's
/// preview is open leaves nothing on screen drawing a disposed bitmap. A search that drops the hovered book hides its
/// row but leaves the row's preview open; the compositor draws only what is invalidated, so the test invalidates
/// every image on screen, as a later move of the popup or the pointer does.
/// </summary>
public class BookListCoverReleaseTests : HeadlessTest
{
    private static readonly byte[] OnePixelPng = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+M8AAAMBAQDJ/pLvAAAAAElFTkSuQmCC");

    [Theory]
    [InlineData("Atlas of Lost Places")] // the search drops the hovered book
    [InlineData("Map Men")]              // the search keeps it, as a new row
    public Task ASearchWhileACoverPreviewIsOpen_RendersWithoutADisposedBitmap(string hoveredTitle) => RunUi(async () =>
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var host = TestHost.Create();
        var images = host.Resolve<IBookImageService>();
        foreach (var title in new[] { "Atlas of Lost Places", "Map Men" })
        {
            var book = await SeedData.AddBookAsync(host, title, cancellationToken);
            await images.SavePrimaryBookImageAsync(book.BookId, OnePixelPng, cancellationToken);
        }

        var vm = host.Resolve<BookListViewModel>();
        vm.ThumbnailColumnVisible = true;
        await vm.LoadBooksAsync(cancellationToken);
        var view = new BookListView { DataContext = vm };
        var window = new Window { Content = view, Width = 900, Height = 640 };
        window.Show();
        await Ui.PumpUntil(() => vm.Books.All(row => row.CoverThumbnail is not null), cancellationToken);

        var hovered = vm.Books.Single(row => row.Title == hoveredTitle);
        hovered.RequestHoverImageLoad();
        await Ui.PumpUntil(() => hovered.TooltipBitmap is not null, cancellationToken);
        var coverCell = view.GetVisualDescendants().OfType<Control>()
            .First(control => ReferenceEquals(control.DataContext, hovered) && ToolTip.GetTip(control) is not null);
        ToolTip.SetIsOpen(coverCell, true);
        Ui.Pump();
        Assert.True(ToolTip.GetIsOpen(coverCell));
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Ui.Pump();

        vm.SearchText = "map";
        await Ui.PumpUntil(() => !vm.Books.Contains(hovered), cancellationToken);

        var thrown = Record.Exception(() =>
        {
            foreach (var image in window.GetVisualDescendants().OfType<Image>())
                image.InvalidateVisual();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Ui.Pump();
        });
        Assert.Null(thrown);
        window.Close();
    });
}
