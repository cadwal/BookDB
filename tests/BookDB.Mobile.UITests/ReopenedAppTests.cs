using System.Threading.Tasks;
using Avalonia.Controls;
using BookDB.Mobile.Tests;
using BookDB.Mobile.ViewModels;
using BookDB.Mobile.Views;
using Xunit;

namespace BookDB.Mobile.UITests;

/// <summary>Android may start a second activity in a process that still holds the first one's view.</summary>
public class ReopenedAppTests : HeadlessTest
{
    [Fact]
    public Task ASecondActivity_ShowsTheSameShell_WhileTheFirstStillHoldsItsView() => RunUi(() =>
    {
        var shell = new MainViewModel(
            new FakeIdentityStore(paired: false), ScreenRegistry.Connected(), ScreenRegistry.Pages());
        var createView = App.MainViewFactory(shell);

        var first = Phone.Show(createView());
        var second = Phone.Show(createView());

        Assert.Same(shell, ((Control)second.Content!).DataContext);
        Assert.Single(second.Descendants<PairingView>());

        first.Close();
        second.Close();
        return Task.CompletedTask;
    });
}
