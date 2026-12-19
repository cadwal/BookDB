using System.Threading.Tasks;
using BookDB.Desktop.Companion;
using Microsoft.Extensions.DependencyInjection;

namespace BookDB.Desktop.Windows;

public sealed partial class WindowService
{
    public async Task ShowPairingDialogAsync()
    {
        var viewModel = _serviceProvider.GetRequiredService<PairingDialogViewModel>();
        var window = new PairingDialog { DataContext = viewModel };
        viewModel.CloseDialog = _ => window.Close();

        // The code rotates while the dialog is open, so the view model's clock runs only that long.
        viewModel.Start();
        window.Closed += (_, _) =>
        {
            _secondaryWindows.Remove(window);
            viewModel.Dispose();
        };

        _secondaryWindows.Add(window);
        await window.ShowDialog<object?>(GetMainWindow());
    }
}
