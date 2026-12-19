using System;
using System.Threading;
using System.Threading.Tasks;
using BookDB.Contracts;
using Avalonia.Controls;
using BookDB.Mobile.Connection;
using BookDB.Mobile.Platform;
using BookDB.Mobile.Scanning;
using BookDB.Mobile.Upload;
using SkiaSharp;

namespace BookDB.Mobile.UITests;

/// <summary>An open connection to a stub desktop. The view-model tests each keep a private one of these; the
/// smokes need it across several screens, so it lives here.</summary>
internal sealed class StubConnection : ICompanionConnection
{
    public StubConnection(IBookScannerService service) => Service = service;

    public IBookScannerService Service { get; }

    public void Dispose() { }
}

/// <summary>An upload that reports one book saved and stops — enough for the sending screen to render a row in
/// a settled state. What the upload service actually does is the view-model tests' business.</summary>
internal sealed class StubUploadService : IUploadService
{
    public Task<UploadResult> RunAsync(Action<BatchItemStatus> onStatus, CancellationToken ct = default)
    {
        onStatus(new BatchItemStatus { ClientItemId = "a1", State = BatchItemState.Saved });
        return Task.FromResult(UploadResult.Completed);
    }
}

/// <summary>Counts the keyboard requests a view makes of the head, installed as <see cref="App.Platform"/> for the
/// length of one test. The rest is the head's own and no view under test reaches it.</summary>
internal sealed class KeyboardRecordingPlatform : IMobilePlatform, IDisposable
{
    private readonly IMobilePlatform? _previous;

    public KeyboardRecordingPlatform()
    {
        _previous = App.Platform;
        App.Platform = this;
    }

    public int KeyboardRequests { get; private set; }

    public void ShowKeyboard(TopLevel topLevel) => KeyboardRequests++;

    public void Dispose() => App.Platform = _previous;

    public string AppDataDirectory => throw new NotSupportedException();

    public IFileSharer CreateFileSharer() => throw new NotSupportedException();

    public IPackagedFiles CreatePackagedFiles() => throw new NotSupportedException();

    public IBarcodeScanner CreateBarcodeScanner() => throw new NotSupportedException();

    public IDocumentScanner CreateDocumentScanner() => throw new NotSupportedException();

    public ICaptureAvailabilityProbe CreateCaptureAvailabilityProbe() => throw new NotSupportedException();

    public IDeviceSettings CreateDeviceSettings() => throw new NotSupportedException();
}

internal static class TestJpeg
{
    /// <summary>A real one-pixel JPEG, so a smoke that renders a photo decodes bytes the platform accepts
    /// rather than falling into the converter's empty-slot path.</summary>
    public static byte[] OnePixel()
    {
        using var bitmap = new SKBitmap(1, 1);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.CornflowerBlue);
        using var encoded = bitmap.Encode(SKEncodedImageFormat.Jpeg, 90)
            ?? throw new InvalidOperationException("SkiaSharp declined to encode a 1×1 JPEG.");
        return encoded.ToArray();
    }
}
