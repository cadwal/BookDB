using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using BookDB.Data;
using BookDB.Data.DbContexts;
using BookDB.Logic.Cataloguing;
using BookDB.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace BookDB.Logic.Books;

public sealed class BookImageService : IBookImageService
{
    private readonly IDbContextFactory<BookDbContext> _factory;

    public BookImageService(IDbContextFactory<BookDbContext> factory)
    {
        _factory = factory;
    }

    public async Task<byte[]?> GetBookPrimaryCoverBytesAsync(int bookId, CancellationToken ct = default)
    {
        await using var dbContext = await _factory.CreateDbContextAsync(ct);
        var image = await dbContext.BookImages
            .Where(i => i.BookId == bookId && i.IsPrimary)
            .Select(i => new { i.ImageData })
            .FirstOrDefaultAsync(ct);
        return image?.ImageData;
    }

    public async Task SavePrimaryBookImageAsync(int bookId, byte[] imageData, CancellationToken ct = default)
    {
        await using var dbContext = await _factory.CreateDbContextAsync(ct);

        var existingPrimary = await dbContext.BookImages
            .FirstOrDefaultAsync(i => i.BookId == bookId && i.IsPrimary, ct);
        if (existingPrimary != null)
            dbContext.BookImages.Remove(existingPrimary);

        dbContext.BookImages.Add(new BookImage
        {
            BookId = bookId,
            ImageData = imageData,
            MimeType = ImageHelpers.DetectMimeType(imageData),
            IsPrimary = true,
            DisplayOrder = 0,
            Added = DateTime.UtcNow
        });
        await dbContext.SaveChangesAsync(ct);
    }

    public async Task RemovePrimaryBookImageAsync(int bookId, CancellationToken ct = default)
    {
        await using var dbContext = await _factory.CreateDbContextAsync(ct);
        var primary = await dbContext.BookImages
            .FirstOrDefaultAsync(i => i.BookId == bookId && i.IsPrimary, ct);
        if (primary is not null)
        {
            dbContext.BookImages.Remove(primary);
            await dbContext.SaveChangesAsync(ct);
        }
    }

    public async Task<IReadOnlyList<BookImage>> GetBookImagesAsync(int bookId, CancellationToken ct = default)
    {
        await using var dbContext = await _factory.CreateDbContextAsync(ct);
        return await dbContext.BookImages
            .AsNoTracking()
            .Where(bi => bi.BookId == bookId)
            .Include(bi => bi.BookImageType)
            .OrderBy(bi => bi.DisplayOrder)
            .ToListAsync(ct);
    }

    /// <summary>
    /// Replaces the image the editor shows for the type, the first in display order, and puts the new one in its place.
    /// A front cover becomes the book's primary, whichever image was primary before.
    /// </summary>
    public Task SaveBookImageByTypeAsync(int bookId, int imageTypeId, byte[] data, CancellationToken ct = default) =>
        _factory.InTransactionAsync(async dbContext =>
        {
            var replaced = await dbContext.BookImages
                .Where(i => i.BookId == bookId && i.BookImageTypeId == imageTypeId)
                .OrderBy(i => i.DisplayOrder).ThenBy(i => i.BookImageId)
                .Select(i => new { i.BookImageId, i.DisplayOrder })
                .FirstOrDefaultAsync(ct);
            if (replaced is not null)
                await dbContext.BookImages.Where(i => i.BookImageId == replaced.BookImageId).ExecuteDeleteAsync(ct);

            var isPrimary = imageTypeId == BookImageTypeId.FrontCover;
            if (isPrimary)
                await ClearPrimaryAsync(dbContext, bookId, ct);

            dbContext.BookImages.Add(new BookImage
            {
                BookId = bookId,
                ImageData = data,
                MimeType = ImageHelpers.DetectMimeType(data),
                IsPrimary = isPrimary,
                DisplayOrder = replaced?.DisplayOrder ?? imageTypeId,
                BookImageTypeId = imageTypeId,
                Added = DateTime.UtcNow
            });
            await dbContext.SaveChangesAsync(ct);
        }, ct);

    private static Task ClearPrimaryAsync(BookDbContext dbContext, int bookId, CancellationToken cancellationToken) =>
        dbContext.BookImages
            .Where(i => i.BookId == bookId && i.IsPrimary)
            .ExecuteUpdateAsync(s => s.SetProperty(i => i.IsPrimary, false), cancellationToken);

    // A primary that is still a front cover stays; otherwise the first front cover takes over, if there is one. With
    // none, the primary stays where it is, whatever its type: it is the list's thumbnail.
    private static async Task KeepPrimaryOnAFrontCoverAsync(
        BookDbContext dbContext, int bookId, CancellationToken cancellationToken)
    {
        var frontCovers = dbContext.BookImages
            .Where(i => i.BookId == bookId && i.BookImageTypeId == BookImageTypeId.FrontCover);
        if (await frontCovers.AnyAsync(i => i.IsPrimary, cancellationToken))
            return;

        var first = await frontCovers
            .OrderBy(i => i.DisplayOrder).ThenBy(i => i.BookImageId)
            .Select(i => (int?)i.BookImageId)
            .FirstOrDefaultAsync(cancellationToken);
        if (first is not { } imageId)
            return;

        await ClearPrimaryAsync(dbContext, bookId, cancellationToken);
        await dbContext.BookImages
            .Where(i => i.BookImageId == imageId)
            .ExecuteUpdateAsync(s => s.SetProperty(i => i.IsPrimary, true), cancellationToken);
    }

    public async Task RemoveBookImageByTypeAsync(int bookId, int imageTypeId, CancellationToken ct = default)
    {
        await using var dbContext = await _factory.CreateDbContextAsync(ct);
        await dbContext.BookImages
            .Where(i => i.BookId == bookId && i.BookImageTypeId == imageTypeId)
            .ExecuteDeleteAsync(ct);
    }

    public async Task<byte[]?> GetBookThumbnailBytesAsync(int bookId, CancellationToken ct = default)
    {
        await using var dbContext = await _factory.CreateDbContextAsync(ct);

        var thumbnail = await dbContext.BookImages
            .Where(i => i.BookId == bookId && i.BookImageTypeId == 1)
            .Select(i => i.ImageData)
            .FirstOrDefaultAsync(ct);

        if (thumbnail == null)
        {
            thumbnail = await dbContext.BookImages
                .Where(i => i.BookId == bookId && i.IsPrimary)
                .Select(i => i.ImageData)
                .FirstOrDefaultAsync(ct);
        }

        return thumbnail;
    }

    public async Task ReorderBookImageAsync(int bookId, int imageId, int newDisplayOrder, CancellationToken ct = default)
    {
        await using var dbContext = await _factory.CreateDbContextAsync(ct);
        await dbContext.BookImages
            .Where(i => i.BookId == bookId && i.BookImageId == imageId)
            .ExecuteUpdateAsync(s => s.SetProperty(i => i.DisplayOrder, newDisplayOrder), ct);
    }

    public Task ReassignBookImageTypeAsync(int bookId, int imageId, int newTypeId, CancellationToken ct = default) =>
        _factory.InTransactionAsync(async dbContext =>
        {
            var changed = await dbContext.BookImages
                .Where(i => i.BookId == bookId && i.BookImageId == imageId)
                .ExecuteUpdateAsync(s => s.SetProperty(i => i.BookImageTypeId, newTypeId), ct);
            if (changed > 0)
                await KeepPrimaryOnAFrontCoverAsync(dbContext, bookId, ct);
        }, ct);

    public async Task<byte[]?> GetBookImageBytesAsync(int bookId, int imageId, CancellationToken ct = default)
    {
        await using var dbContext = await _factory.CreateDbContextAsync(ct);
        return await dbContext.BookImages
            .Where(i => i.BookId == bookId && i.BookImageId == imageId)
            .Select(i => i.ImageData)
            .SingleOrDefaultAsync(ct);
    }

    public Task RemoveBookImageByIdAsync(int bookId, int imageId, CancellationToken ct = default) =>
        _factory.InTransactionAsync(async dbContext =>
        {
            var removed = await dbContext.BookImages
                .Where(i => i.BookId == bookId && i.BookImageId == imageId)
                .ExecuteDeleteAsync(ct);
            if (removed > 0)
                await KeepPrimaryOnAFrontCoverAsync(dbContext, bookId, ct);
        }, ct);
}
