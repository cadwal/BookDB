using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using BookDB.Mobile.Localization;
using BookDB.Mobile.Platform;
using BookDB.Mobile.Tests;
using BookDB.Mobile.ViewModels;
using BookDB.Mobile.Views;
using Xunit;

namespace BookDB.Mobile.UITests;

/// <summary>
/// The notices a release carries run to about 400 KB, some 2500 paragraphs. Laid out whole they would stall the
/// phone on the way in, so the page lays out only what is on screen, and scrolling still reaches the end. The
/// test reads more paragraphs than that, for room as packages are added.
/// </summary>
public class LicensesPageTests : HeadlessTest
{
    private const int ParagraphCount = 4000;

    private static FakePackagedFiles LongNotices()
    {
        var files = new FakePackagedFiles();
        files.Files[IPackagedFiles.ThirdPartyNotices] = string.Join(
            "\n\n", Enumerable.Range(1, ParagraphCount).Select(i => $"Paragraph {i} of the notices"));
        return files;
    }

    [Fact]
    public Task ThePage_LaysOutOnlyTheParagraphsOnScreen_AndScrollsToTheLast() => RunUi(() =>
    {
        var page = new LicensesViewModel(LongNotices());
        var window = Phone.Show(new LicensesView { DataContext = page });

        var realized = window.Descendants<TextBlock>().Count(block => block.Text?.StartsWith("Paragraph ") == true);
        Assert.InRange(realized, 1, ParagraphCount / 10);

        var list = window.Find<ItemsControl>();
        list.ScrollToBottom();
        // The extent is estimated until the last items are measured, so a second pull settles at the true end.
        list.ScrollToBottom();

        var last = window.Showing($"Paragraph {ParagraphCount} of the notices").SingleOrDefault();
        Assert.True(last is not null, "the last paragraph is not reached by scrolling to the end");
        Assert.True(window.IsOnScreen(last!), "the last paragraph is below the bottom of the screen");

        window.Close();
        return Task.CompletedTask;
    });

    [Fact]
    public Task SettingsLicensesButton_OpensThePage() => RunUi(() =>
    {
        var shell = new MainViewModel(
            new FakeIdentityStore(paired: true), ScreenRegistry.Connected(), ScreenRegistry.Pages());
        var window = Phone.Show(new MainView { DataContext = shell });
        shell.NavigateTo(HubDestination.Settings);
        Phone.Pump();

        var settings = Assert.IsType<SettingsViewModel>(shell.CurrentPage);
        var button = window.ButtonFor(settings.OpenLicensesCommand);
        Assert.Equal(Resources.Licenses_Title, button.Content);
        button.Command!.Execute(null);
        Phone.Pump();

        Assert.IsType<LicensesViewModel>(shell.CurrentPage);
        Assert.NotEmpty(window.Showing("Copyright (c) BookDB"));

        window.Close();
        return Task.CompletedTask;
    });
}
