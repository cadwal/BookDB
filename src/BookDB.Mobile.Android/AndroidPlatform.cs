using BookDB.Mobile.Platform;
using BookDB.Mobile.Scanning;
using Android.Content;
using Android.Runtime;
using Android.Views;
using Android.Views.InputMethods;
using Avalonia.Android;
using Avalonia.Controls;

namespace BookDB.Mobile.Android;

/// <summary>Supplies the shared app with the things only the Android head can provide.</summary>
internal sealed class AndroidPlatform : IMobilePlatform
{
    private readonly Context _context;

    public AndroidPlatform(Context context) => _context = context;

    // The app's private files directory — sandboxed to this app, which is where the paired identity lives.
    public string AppDataDirectory => _context.FilesDir!.AbsolutePath;

    public IFileSharer CreateFileSharer() => new AndroidFileSharer(_context);

    public IPackagedFiles CreatePackagedFiles() => new AndroidPackagedFiles(_context);

    public IBarcodeScanner CreateBarcodeScanner() => new AndroidBarcodeScanner(_context);

    public IDocumentScanner CreateDocumentScanner() => new AndroidDocumentScanner(_context);

    public ICaptureAvailabilityProbe CreateCaptureAvailabilityProbe() => new PlayServicesProbe(_context);

    public IDeviceSettings CreateDeviceSettings() => new AndroidDeviceSettings(_context);

    public void ShowKeyboard(TopLevel topLevel)
    {
        // The handle is Avalonia's drawing surface; Android serves input to the view that holds the window's
        // focus, the surface's host, so that is the one the keyboard is asked for.
        if (topLevel.TryGetPlatformHandle() is not AndroidViewControlHandle { View: { } surface }
            || surface.RootView?.FindFocus() is not { } focused
            || focused.Context?.GetSystemService(Context.InputMethodService)?.JavaCast<InputMethodManager>() is not { } inputMethods)
        {
            return;
        }

        if (focused.HasWindowFocus)
            Show(focused, inputMethods);
        else
            focused.ViewTreeObserver?.AddOnWindowFocusChangeListener(new ShowOnWindowFocus(focused, inputMethods));
    }

    // Implicit, as Avalonia asks for it: Avalonia hides the keyboard only if it was shown implicitly, so an
    // explicit request would leave it up on a page with nothing to type into.
    private static void Show(View focused, InputMethodManager inputMethods) =>
        inputMethods.ShowSoftInput(focused, ShowFlags.Implicit);

    /// <summary>Android shows the keyboard only for a window that has the focus, and the window may still be
    /// getting it back from the camera screen, so the request waits for it.</summary>
    private sealed class ShowOnWindowFocus : Java.Lang.Object, ViewTreeObserver.IOnWindowFocusChangeListener
    {
        private readonly View _focused;
        private readonly InputMethodManager _inputMethods;

        public ShowOnWindowFocus(View focused, InputMethodManager inputMethods)
        {
            _focused = focused;
            _inputMethods = inputMethods;
        }

        public void OnWindowFocusChanged(bool hasFocus)
        {
            if (!hasFocus)
                return;

            _focused.ViewTreeObserver?.RemoveOnWindowFocusChangeListener(this);

            // Posted: Android restarts the window's input when the focus arrives, possibly after this listener.
            _focused.Post(() => Show(_focused, _inputMethods));
        }
    }
}
