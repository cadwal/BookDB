using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.VisualTree;
using BookDB.Mobile.Localization;
using BookDB.Mobile.Tests;
using BookDB.Mobile.ViewModels;
using BookDB.Mobile.Views;
using Xunit;

namespace BookDB.Mobile.UITests;

/// <summary>
/// The scan page moves on to the photos by itself, and its answer went with it: a book no source knew was
/// forgotten by the time its back cover was in the camera. The book page now shows what the scan was told.
/// </summary>
public class BookBuilderPageTests : HeadlessTest
{
    private const string Isbn = "9780441013593";

    private static TextBlock AnswerLine(Window window) =>
        window.GetVisualDescendants().OfType<TextBlock>().Single(block => block.Name == "LookupAnswer");

    [Fact]
    public Task AScannedBook_ShowsTheAnswerTheScanGot() => RunUi(() =>
    {
        var window = Phone.Show(new BookBuilderView
        {
            DataContext = new BookBuilderViewModel(
                Isbn, new FakeDocumentScanner(), new FakeCaptureProbe(), ScreenRegistry.Connected(), (_, _) => { },
                lookupAnswer: Resources.Scan_NotFound),
        });

        var answer = AnswerLine(window);
        Assert.True(answer.IsEffectivelyVisible);
        Assert.Equal(Resources.Scan_NotFound, answer.Text);

        window.Close();
        return Task.CompletedTask;
    });

    [Fact]
    public Task ABookOpenedFromTheBatch_ShowsNoAnswer() => RunUi(() =>
    {
        var window = Phone.Show(new BookBuilderView
        {
            DataContext = new BookBuilderViewModel(
                Isbn, new FakeDocumentScanner(), new FakeCaptureProbe(), ScreenRegistry.Connected(), (_, _) => { },
                editing: new BookDB.Mobile.Staging.StagedBook { ClientItemId = "a1", Isbn = Isbn, Images = [] }),
        });

        Assert.False(AnswerLine(window).IsEffectivelyVisible);

        window.Close();
        return Task.CompletedTask;
    });
}
