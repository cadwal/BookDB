using Avalonia.Controls;
using BookDB.Mobile.Scanning;

namespace BookDB.Mobile.Platform;

/// <summary>The few things the shared app needs from whichever head it is running on: where app-private data
/// lives, how to scan a barcode, how to capture a cover, and how to send the user to the device's own
/// settings, how to hand a file to the share sheet, how to read the files its package carries, and how to raise
/// the on-screen keyboard. The head implements it and hands it to the app at startup.</summary>
public interface IMobilePlatform
{
    string AppDataDirectory { get; }

    IFileSharer CreateFileSharer();

    IPackagedFiles CreatePackagedFiles();

    IBarcodeScanner CreateBarcodeScanner();

    IDocumentScanner CreateDocumentScanner();

    ICaptureAvailabilityProbe CreateCaptureAvailabilityProbe();

    IDeviceSettings CreateDeviceSettings();

    /// <summary>Raises the on-screen keyboard for the field focused in <paramref name="topLevel"/>. Android
    /// raises it for a tap on a field; focus given in code, with the window perhaps still getting its focus back
    /// from the camera screen, has to ask for it.</summary>
    void ShowKeyboard(TopLevel topLevel);
}
