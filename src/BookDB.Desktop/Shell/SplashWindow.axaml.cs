using Avalonia.Controls;

namespace BookDB.Desktop.Shell;

public partial class SplashWindow : Window
{
    public SplashWindow()
    {
        InitializeComponent();
    }

    public SplashWindow(SplashViewModel viewModel) : this()
    {
        DataContext = viewModel;
    }
}
