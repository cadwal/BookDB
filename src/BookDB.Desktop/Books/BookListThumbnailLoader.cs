using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Media.Imaging;
using BookDB.Logic.Books;
using Serilog;

namespace BookDB.Desktop.Books;

public class BookListThumbnailLoader
{
    private readonly IBookImageService _bookImageService;

    public BookListThumbnailLoader(IBookImageService bookImageService)
    {
        _bookImageService = bookImageService;
    }

    private async Task LoadThumbnailBitmapAsync(BookRowViewModel viewModel, CancellationToken ct)
    {
        const int thumbnailWidth = 36;
        // Prefer pre-sized thumbnail (BookImageTypeId=1), fall back to primary cover
        var imageData = await _bookImageService.GetBookThumbnailBytesAsync(viewModel.BookId, ct);
        if (imageData?.Length > 0)
        {
            viewModel.CoverThumbnail = await Task.Run(() =>
            {
                using var ms = new System.IO.MemoryStream(imageData);
                return Bitmap.DecodeToWidth(ms, thumbnailWidth);
            }, ct);
        }
    }

    private async Task LoadTooltipBitmapAsync(BookRowViewModel viewModel, CancellationToken ct)
    {
        const long maxTooltipBytes = 1 * 1024 * 1024;
        var allImages = await _bookImageService.GetBookImagesAsync(viewModel.BookId, ct);
        var bestImage =
            allImages.FirstOrDefault(i => i.BookImageTypeId == 0)
            ?? allImages.FirstOrDefault(i => i.BookImageTypeId == 1)
            ?? allImages.FirstOrDefault(i => i.IsPrimary);

        if (bestImage?.ImageData != null && bestImage.ImageData.LongLength <= maxTooltipBytes)
        {
            var tooltipBytes = bestImage.ImageData;
            var bmp = await Task.Run(() =>
            {
                using var ms = new System.IO.MemoryStream(tooltipBytes);
                return new Bitmap(ms);
            }, ct);

            if (bmp.PixelSize.Width > 3000 || bmp.PixelSize.Height > 4000)
            {
                bmp.Dispose();
                viewModel.TooltipBitmap = null;
                viewModel.TooltipBitmapSizeBytes = null;
            }
            else
            {
                // Size before bitmap: the hover behavior rebuilds the tooltip on the bitmap
                // change, and the size must already be readable in that same pass.
                viewModel.TooltipBitmapSizeBytes = tooltipBytes.LongLength;
                viewModel.TooltipBitmap = bmp;
            }
        }
        else
        {
            viewModel.TooltipBitmap = null;
            viewModel.TooltipBitmapSizeBytes = null;
        }
    }

    public async Task LoadThumbnailsAsync(List<BookRowViewModel> viewModels, CancellationToken ct)
    {
        foreach (var viewModel in viewModels)
        {
            if (ct.IsCancellationRequested) break;
            if (!viewModel.HasCoverImage) continue;
            try { await LoadThumbnailBitmapAsync(viewModel, ct); }
            catch (OperationCanceledException) { break; }
            catch (Exception ex) { Log.Debug(ex, "Failed to load thumbnail for book {BookId}", viewModel.BookId); }
        }
    }

    private async Task LoadGridThumbnailBitmapAsync(BookRowViewModel viewModel, CancellationToken ct)
    {
        const int tileWidth = 140;
        // Same source as the list column (pre-sized thumbnail, falling back to the primary cover),
        // decoded at tile width so grid tiles stay crisp without holding full-size covers in memory.
        var imageData = await _bookImageService.GetBookThumbnailBytesAsync(viewModel.BookId, ct);
        if (imageData?.Length > 0)
        {
            viewModel.GridThumbnail = await Task.Run(() =>
            {
                using var ms = new System.IO.MemoryStream(imageData);
                return Bitmap.DecodeToWidth(ms, tileWidth);
            }, ct);
        }
    }

    public async Task LoadGridThumbnailsAsync(List<BookRowViewModel> viewModels, CancellationToken ct)
    {
        foreach (var viewModel in viewModels)
        {
            if (ct.IsCancellationRequested) break;
            if (!viewModel.HasCoverImage || viewModel.GridThumbnail is not null) continue;
            try { await LoadGridThumbnailBitmapAsync(viewModel, ct); }
            catch (OperationCanceledException) { break; }
            catch (Exception ex) { Log.Debug(ex, "Failed to load grid thumbnail for book {BookId}", viewModel.BookId); }
        }
    }

    // Tooltip bitmaps are full-size decodes; loading one per row would keep the whole
    // library's pixel data in native memory (and pull every cover blob from the server
    // up front). Load on hover instead and keep only the most recent few alive.
    private const int TooltipCacheSize = 8;
    private readonly List<BookRowViewModel> _tooltipLru = [];

    public async Task LoadTooltipOnDemandAsync(BookRowViewModel viewModel)
    {
        if (!viewModel.HasCoverImage) return;
        if (viewModel.TooltipBitmap is not null)
        {
            _tooltipLru.Remove(viewModel);
            _tooltipLru.Add(viewModel);
            return;
        }

        try { await LoadTooltipBitmapAsync(viewModel, CancellationToken.None); }
        catch (Exception ex)
        {
            Log.Debug(ex, "Failed to load tooltip image for book {BookId}", viewModel.BookId);
            return;
        }

        if (viewModel.TooltipBitmap is null) return;
        _tooltipLru.Add(viewModel);
        while (_tooltipLru.Count > TooltipCacheSize)
        {
            var evicted = _tooltipLru[0];
            _tooltipLru.RemoveAt(0);
            evicted.ReleaseTooltip();
        }
    }

    public void Forget(BookRowViewModel viewModel) => _tooltipLru.Remove(viewModel);

    public void ForgetAll() => _tooltipLru.Clear();
}
