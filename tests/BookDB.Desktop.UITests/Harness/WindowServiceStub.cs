using BookDB.Desktop.Windows;
using NSubstitute;

namespace BookDB.Desktop.UITests.Harness;

public static class WindowServiceStub
{
    /// <summary>A window service with no book editor open, so a change to the library is not put off.</summary>
    public static IWindowService WithNoEditorsOpen()
    {
        var windowService = Substitute.For<IWindowService>();
        windowService.CloseBookEditorsAsync().Returns(true);
        return windowService;
    }
}
