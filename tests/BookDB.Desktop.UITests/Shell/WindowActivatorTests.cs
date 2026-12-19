using System.Threading.Tasks;
using Avalonia.Controls;
using BookDB.Desktop.Shell;
using BookDB.Desktop.UITests.Harness;
using Xunit;

namespace BookDB.Desktop.UITests.Shell;

/// <summary>
/// A second launch hands focus to the running window. A minimized or hidden window has to come back as an ordinary
/// window, and the topmost nudge that gets it past the foreground guard must not leave it pinned above the rest.
/// </summary>
public class WindowActivatorTests : HeadlessTest
{
    [Fact]
    public async Task AMinimizedWindow_ComesBackRestoredAndNotPinnedOnTop()
    {
        await RunUi(async () =>
        {
            var window = new Window();
            window.Show();
            window.WindowState = WindowState.Minimized;
            Ui.Pump();

            WindowActivator.BringToFront(window);
            Ui.Pump();

            Assert.Equal(WindowState.Normal, window.WindowState);
            Assert.True(window.IsVisible);
            Assert.True(window.IsActive);
            Assert.False(window.Topmost);
            window.Close();
            await Task.CompletedTask;
        });
    }

    [Fact]
    public async Task AHiddenWindow_IsShownAgain_KeepingAMaximizedState()
    {
        await RunUi(async () =>
        {
            var window = new Window();
            window.Show();
            window.WindowState = WindowState.Maximized;
            window.Hide();
            Ui.Pump();

            WindowActivator.BringToFront(window);
            Ui.Pump();

            Assert.True(window.IsVisible);
            Assert.Equal(WindowState.Maximized, window.WindowState);
            window.Close();
            await Task.CompletedTask;
        });
    }
}
