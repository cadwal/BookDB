using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BookDB.Desktop.Cataloguing;

/// <summary>
/// Represents a single cover option in the merge review — one per source that returned a cover URL.
/// A slot may open as a loading placeholder (IsLoading, no data) and be filled after the dialog
/// is already visible; every display property notifies so the UI absorbs the late arrival.
/// </summary>
public sealed class CoverOption : ObservableObject
{
    public string SourceName { get; init; } = string.Empty;
    public string? RemoteUrl { get; init; }

    public byte[]? ImageData
    {
        get;
        set { if (SetProperty(ref field, value)) OnPropertyChanged(nameof(CoverInfo)); }
    }

    /// <summary>True while this slot's cover is still downloading.</summary>
    public bool IsLoading
    {
        get;
        set => SetProperty(ref field, value);
    }

    public Bitmap? ThumbnailBitmap
    {
        get;
        set => SetProperty(ref field, value);
    }

    public Bitmap? FullBitmap
    {
        get;
        set { if (SetProperty(ref field, value)) OnPropertyChanged(nameof(CoverInfo)); }
    }

    /// <summary>Human-readable dimensions and file size, e.g. "1024×768 · 42 KB".</summary>
    public string? CoverInfo => FullBitmap is not null
                    ? $"{FullBitmap.PixelSize.Width}\u00d7{FullBitmap.PixelSize.Height} \u00b7 {(ImageData?.Length ?? 0) / 1024} KB"
                    : null;

    public bool IsSelected
    {
        get;
        set => SetProperty(ref field, value);
    }
}
