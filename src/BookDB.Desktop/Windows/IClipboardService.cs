using System.Threading.Tasks;

namespace BookDB.Desktop.Windows;

public interface IClipboardService
{
    Task SetTextAsync(string text);
}
