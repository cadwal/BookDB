using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using BookDB.Desktop.Books;
using BookDB.Logic.Books;
using NSubstitute;
using Xunit;

namespace BookDB.Desktop.Tests.Books;

/// <summary>
/// The loader's loop contract: which rows it asks the image service about, what a failure or a
/// cancellation does to the rest of the batch, and that nothing is decoded for rows without a cover.
/// </summary>
public sealed class BookListThumbnailLoaderTests
{
    private readonly IBookImageService _imageService = Substitute.For<IBookImageService>();

    private BookListThumbnailLoader CreateLoader() => new(_imageService);

    private static BookRowViewModel Row(int bookId, bool hasCoverImage = true) =>
        new() { BookId = bookId, Title = "Book " + bookId, HasCoverImage = hasCoverImage };

    [Fact]
    public async Task LoadThumbnails_SkipsRowsWithoutCover()
    {
        _imageService.GetBookThumbnailBytesAsync(Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<byte[]?>(null));

        await CreateLoader().LoadThumbnailsAsync(
            [Row(1, hasCoverImage: false), Row(2), Row(3, hasCoverImage: false)], CancellationToken.None);

        await _imageService.Received(1).GetBookThumbnailBytesAsync(2, Arg.Any<CancellationToken>());
        await _imageService.DidNotReceive().GetBookThumbnailBytesAsync(1, Arg.Any<CancellationToken>());
        await _imageService.DidNotReceive().GetBookThumbnailBytesAsync(3, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task LoadThumbnails_AlreadyCancelled_RequestsNothing()
    {
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        await CreateLoader().LoadThumbnailsAsync([Row(1), Row(2)], cancellation.Token);

        await _imageService.DidNotReceiveWithAnyArgs().GetBookThumbnailBytesAsync(default, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task LoadThumbnails_FailureOnOneRow_DoesNotStopTheBatch()
    {
        _imageService.GetBookThumbnailBytesAsync(1, Arg.Any<CancellationToken>())
            .Returns<Task<byte[]?>>(_ => throw new InvalidOperationException("boom"));
        _imageService.GetBookThumbnailBytesAsync(2, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<byte[]?>(null));

        await CreateLoader().LoadThumbnailsAsync([Row(1), Row(2)], CancellationToken.None);

        await _imageService.Received(1).GetBookThumbnailBytesAsync(2, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task LoadThumbnails_CancellationOnOneRow_StopsTheBatch()
    {
        _imageService.GetBookThumbnailBytesAsync(1, Arg.Any<CancellationToken>())
            .Returns<Task<byte[]?>>(_ => throw new OperationCanceledException());

        await CreateLoader().LoadThumbnailsAsync([Row(1), Row(2)], CancellationToken.None);

        await _imageService.DidNotReceive().GetBookThumbnailBytesAsync(2, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task LoadGridThumbnails_SkipsRowsWithoutCover()
    {
        _imageService.GetBookThumbnailBytesAsync(Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<byte[]?>(null));

        await CreateLoader().LoadGridThumbnailsAsync(
            [Row(1, hasCoverImage: false), Row(2)], CancellationToken.None);

        await _imageService.Received(1).GetBookThumbnailBytesAsync(2, Arg.Any<CancellationToken>());
        await _imageService.DidNotReceive().GetBookThumbnailBytesAsync(1, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task LoadGridThumbnails_FailureOnOneRow_DoesNotStopTheBatch()
    {
        _imageService.GetBookThumbnailBytesAsync(1, Arg.Any<CancellationToken>())
            .Returns<Task<byte[]?>>(_ => throw new InvalidOperationException("boom"));
        _imageService.GetBookThumbnailBytesAsync(2, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<byte[]?>(null));

        await CreateLoader().LoadGridThumbnailsAsync([Row(1), Row(2)], CancellationToken.None);

        await _imageService.Received(1).GetBookThumbnailBytesAsync(2, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task LoadGridThumbnails_CancellationOnOneRow_StopsTheBatch()
    {
        _imageService.GetBookThumbnailBytesAsync(1, Arg.Any<CancellationToken>())
            .Returns<Task<byte[]?>>(_ => throw new OperationCanceledException());

        await CreateLoader().LoadGridThumbnailsAsync([Row(1), Row(2)], CancellationToken.None);

        await _imageService.DidNotReceive().GetBookThumbnailBytesAsync(2, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task LoadTooltipOnDemand_RowWithoutCover_RequestsNothing()
    {
        await CreateLoader().LoadTooltipOnDemandAsync(Row(1, hasCoverImage: false));

        await _imageService.DidNotReceiveWithAnyArgs().GetBookImagesAsync(default, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task LoadTooltipOnDemand_NoImages_LeavesTooltipEmpty()
    {
        _imageService.GetBookImagesAsync(1, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<BookDB.Models.Entities.BookImage>>([]));
        var row = Row(1);

        await CreateLoader().LoadTooltipOnDemandAsync(row);

        Assert.Null(row.TooltipBitmap);
        Assert.Null(row.TooltipBitmapSizeBytes);
    }

    [Fact]
    public async Task LoadTooltipOnDemand_ServiceFailure_IsSwallowed()
    {
        _imageService.GetBookImagesAsync(1, Arg.Any<CancellationToken>())
            .Returns<Task<IReadOnlyList<BookDB.Models.Entities.BookImage>>>(_ => throw new InvalidOperationException("boom"));
        var row = Row(1);

        await CreateLoader().LoadTooltipOnDemandAsync(row);

        Assert.Null(row.TooltipBitmap);
    }
}
