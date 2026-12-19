using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using BookDB.Desktop.Import;
using BookDB.Desktop.Localization;
using BookDB.Desktop.UITests.Harness;
using BookDB.Logic.Import;
using Xunit;

namespace BookDB.Desktop.UITests.Import;

/// <summary>
/// The wizard's confirm and report pages at its default size and larger: the list on each has room for rows whatever
/// stands beside it, takes the height a larger window leaves, and realizes only the rows it shows.
/// </summary>
public class ImportPageHeightTests : HeadlessTest
{
    // What the wizard's default 700 x 580 leaves a page between its title and its buttons.
    private const double PageWidth = 700;
    private const double PageHeight = 440;
    private const int Books = 500;

    [Fact]
    public Task ConfirmPage_WithFourCurrencies_ShowsTheBooks_AndReachesItsEnd() => RunUi(() =>
    {
        var page = new ImportStep3ViewModel { Summary = "One\nTwo\nThree\nFour\nFive\nSix" };
        foreach (var symbol in new[] { "kr", "$", "SEK", "£" })
            page.Currencies.Add(new ImportCurrencyChoice(new ImportCurrencyRow(symbol, 3, null)));
        for (var i = 0; i < Books; i++)
            page.NewBooks.Add(new ImportBookRow($"Book {i}", null, null));
        var window = Show(new ImportStep3View { DataContext = page });

        var grid = window.Find<DataGrid>();
        AssertListsRows(grid);
        var scroller = window.Find<ScrollViewer>("Page");
        Assert.True(scroller.Extent.Height > scroller.Viewport.Height);
        scroller.ScrollToEnd();
        Ui.Pump();
        var help = window.Descendants<TextBlock>().Single(text => text.Text == Resources.Import_Step3_HelpText);
        Assert.True(help.TranslatePoint(new(0, help.Bounds.Height), window)!.Value.Y <= PageHeight);

        AssertTakesTheHeightOfALargerWindow(window, grid);
        window.Close();
        return Task.CompletedTask;
    });

    [Fact]
    public Task ReportPage_TheFills_TakeTheHeightOfALargerWindow_AndKeepWhatFollowsInReach() => RunUi(() =>
    {
        var page = new ImportStep5ViewModel { Errors = ["An error"], Notes = ["A note"] };
        for (var i = 0; i < Books; i++)
            page.Fills.Add(new ImportFillRow($"Book {i}", "Weight", "4 oz"));
        var window = Show(new ImportStep5View { DataContext = page });
        var expander = window.Find<Expander>();
        var note = window.Descendants<SelectableTextBlock>().Single(text => text.Text == "A note");

        // Collapsed, the notes stand right under it.
        var collapsed = note.TranslatePoint(default, window)!.Value.Y;
        Assert.True(collapsed - expander.TranslatePoint(new(0, expander.Bounds.Height), window)!.Value.Y < 150);

        expander.IsExpanded = true;
        Ui.Pump();
        var grid = window.Find<DataGrid>();
        AssertListsRows(grid);
        var scroller = window.Find<ScrollViewer>("Page");
        scroller.ScrollToEnd();
        Ui.Pump();
        Assert.True(note.TranslatePoint(new(0, note.Bounds.Height), window)!.Value.Y <= PageHeight);

        AssertTakesTheHeightOfALargerWindow(window, grid);
        window.Close();
        return Task.CompletedTask;
    });

    private static Window Show(Control page)
    {
        var window = new Window { Content = page, Width = PageWidth, Height = PageHeight };
        window.Show();
        Ui.Pump();
        return window;
    }

    private static void AssertListsRows(DataGrid grid)
    {
        var rows = grid.Descendants<DataGridRow>().Where(row => row.IsVisible).ToList();
        var whole = rows.Count(row => row.TranslatePoint(new(0, row.Bounds.Height), grid)!.Value.Y <= grid.Bounds.Height);
        Assert.True(whole >= 3, $"{whole} whole rows in a list {grid.Bounds.Height} high");
        Assert.True(rows.Count < 50, $"{rows.Count} rows realized");
    }

    private static void AssertTakesTheHeightOfALargerWindow(Window window, DataGrid grid)
    {
        window.Height = 1100;
        Ui.Pump();
        var scroller = window.Find<ScrollViewer>("Page");
        Assert.True(scroller.Extent.Height <= scroller.Viewport.Height, $"{scroller.Extent} in {scroller.Viewport}");
        // All but the last pixel of the page's height is used, its margin apart.
        var page = window.Find<LeftoverHeightPanel>();
        Assert.True(page.Bounds.Height >= scroller.Viewport.Height - 34, $"{page.Bounds} in {scroller.Viewport}");
        Assert.True(grid.Bounds.Height > 400, $"a list {grid.Bounds.Height} high in a window of {window.Height}");
        Assert.True(grid.Descendants<DataGridRow>().Count < 80);
    }
}
