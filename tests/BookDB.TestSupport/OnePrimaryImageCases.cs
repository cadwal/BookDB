using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using BookDB.Data.DbContexts;
using BookDB.Logic.Books;
using BookDB.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BookDB.TestSupport;

/// <summary>
/// A book has one primary image, held by the schema, which every engine's class inherits: a second is refused, and
/// the image editor's writes keep to it. Replacing the front cover replaces the one the editor shows, whichever image
/// was primary, and the primary is a front cover, where the book has one, after an image changes type or goes. Each
/// case has a book of its own, so the engines that share one database across tests need no fresh library.
/// </summary>
public abstract class OnePrimaryImageCases
{
    private static readonly byte[] Replacement = [0xFF, 0xD8, 0xFF, 0xE1, 0xFF];

    /// <summary>Why the engine cannot run here, or null when it can.</summary>
    protected virtual string? SkipReason => null;

    /// <summary>A migrated library on the engine.</summary>
    protected abstract Task<IDbContextFactory<BookDbContext>> CreateFactoryAsync(CancellationToken cancellationToken);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private sealed record Image(int TypeId, int DisplayOrder, bool IsPrimary);

    private static byte[] Picture(int number) => [0xFF, 0xD8, 0xFF, 0xE0, (byte)number];

    /// <summary>A book with the given images; image n holds <see cref="Picture"/> n.</summary>
    private async Task<(IDbContextFactory<BookDbContext> Factory, int BookId, int[] ImageIds)> SeedAsync(params Image[] images)
    {
        Assert.SkipWhen(SkipReason is not null, SkipReason ?? string.Empty);
        var factory = await CreateFactoryAsync(Token);
        await using var db = await factory.CreateDbContextAsync(Token);
        var book = new Book { Title = "Covered " + Guid.NewGuid().ToString("N") };
        db.Books.Add(book);
        await db.SaveChangesAsync(Token);
        var ids = new int[images.Length];
        for (var number = 0; number < images.Length; number++)
        {
            var row = new BookImage
            {
                BookId = book.BookId, ImageData = Picture(number), BookImageTypeId = images[number].TypeId,
                DisplayOrder = images[number].DisplayOrder, IsPrimary = images[number].IsPrimary,
            };
            db.BookImages.Add(row);
            await db.SaveChangesAsync(Token);
            ids[number] = row.BookImageId;
        }
        return (factory, book.BookId, ids);
    }

    private static async Task<BookImage[]> ImagesAsync(IDbContextFactory<BookDbContext> factory, int bookId)
    {
        await using var db = await factory.CreateDbContextAsync(Token);
        return await db.BookImages.Where(image => image.BookId == bookId)
            .OrderBy(image => image.BookImageTypeId).ThenBy(image => image.DisplayOrder).ToArrayAsync(Token);
    }

    [Fact]
    public async Task ASecondPrimaryImage_IsRefused()
    {
        var (factory, bookId, _) = await SeedAsync(new Image(BookImageTypeId.FrontCover, 0, true));

        await using var db = await factory.CreateDbContextAsync(Token);
        db.BookImages.Add(new BookImage { BookId = bookId, ImageData = Picture(1), IsPrimary = true, DisplayOrder = 1 });

        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync(Token));
    }

    [Fact]
    public async Task ReplacingTheFrontCover_KeepsOnePrimary()
    {
        var (factory, bookId, _) = await SeedAsync(new Image(BookImageTypeId.FrontCover, 0, true));

        await new BookImageService(factory).SaveBookImageByTypeAsync(bookId, BookImageTypeId.FrontCover, Replacement, Token);

        var image = Assert.Single(await ImagesAsync(factory, bookId));
        Assert.True(image.IsPrimary);
        Assert.Equal(Replacement, image.ImageData);
    }

    [Fact]
    public async Task ReplacingTheFrontCover_WhenAnotherFrontCoverIsPrimary_ReplacesTheOneShownFirst()
    {
        var (factory, bookId, _) = await SeedAsync(
            new Image(BookImageTypeId.FrontCover, 1, true), new Image(BookImageTypeId.FrontCover, 0, false));

        await new BookImageService(factory).SaveBookImageByTypeAsync(bookId, BookImageTypeId.FrontCover, Replacement, Token);

        var images = await ImagesAsync(factory, bookId);
        Assert.Equal([Replacement, Picture(0)], images.Select(image => image.ImageData));
        Assert.Equal([true, false], images.Select(image => image.IsPrimary));
    }

    [Fact]
    public async Task ReplacingTheFrontCover_WhenABackCoverIsPrimary_KeepsTheBackCover()
    {
        var (factory, bookId, _) = await SeedAsync(new Image(BookImageTypeId.BackCover, 0, true));

        await new BookImageService(factory).SaveBookImageByTypeAsync(bookId, BookImageTypeId.FrontCover, Replacement, Token);

        var images = await ImagesAsync(factory, bookId);
        Assert.Equal([Replacement, Picture(0)], images.Select(image => image.ImageData));
        Assert.Equal([true, false], images.Select(image => image.IsPrimary));
    }

    [Fact]
    public async Task ReplacingOneOfSeveralImagesOfAType_PutsTheNewOneInItsPlace()
    {
        var (factory, bookId, _) = await SeedAsync(
            new Image(BookImageTypeId.BackCover, 1, false), new Image(BookImageTypeId.BackCover, 0, false));

        await new BookImageService(factory).SaveBookImageByTypeAsync(bookId, BookImageTypeId.BackCover, Replacement, Token);

        Assert.Equal([Replacement, Picture(0)], (await ImagesAsync(factory, bookId)).Select(image => image.ImageData));
    }

    [Fact]
    public async Task ThePrimaryMadeABackCover_HandsThePrimaryToTheNextFrontCover()
    {
        var (factory, bookId, imageIds) = await SeedAsync(
            new Image(BookImageTypeId.FrontCover, 0, true), new Image(BookImageTypeId.FrontCover, 2, false),
            new Image(BookImageTypeId.FrontCover, 1, false));

        await new BookImageService(factory).ReassignBookImageTypeAsync(bookId, imageIds[0], BookImageTypeId.BackCover, Token);

        var primary = Assert.Single(await ImagesAsync(factory, bookId), image => image.IsPrimary);
        Assert.Equal(imageIds[2], primary.BookImageId);
    }

    [Fact]
    public async Task AnImageMadeTheOnlyFrontCover_BecomesThePrimary()
    {
        var (factory, bookId, imageIds) = await SeedAsync(
            new Image(BookImageTypeId.BackCover, 0, false), new Image(BookImageTypeId.Spine, 0, false));

        await new BookImageService(factory).ReassignBookImageTypeAsync(bookId, imageIds[0], BookImageTypeId.FrontCover, Token);

        var primary = Assert.Single(await ImagesAsync(factory, bookId), image => image.IsPrimary);
        Assert.Equal(imageIds[0], primary.BookImageId);
    }

    [Fact]
    public async Task WithNoFrontCover_ABackCoverThatIsPrimary_StaysPrimaryWhenAnotherImageChangesOrGoes()
    {
        var (factory, bookId, imageIds) = await SeedAsync(
            new Image(BookImageTypeId.BackCover, 0, true), new Image(BookImageTypeId.Spine, 0, false),
            new Image(BookImageTypeId.Spine, 1, false));
        var service = new BookImageService(factory);

        await service.ReassignBookImageTypeAsync(bookId, imageIds[1], BookImageTypeId.BackCover, Token);
        await service.RemoveBookImageByIdAsync(bookId, imageIds[2], Token);

        var primary = Assert.Single(await ImagesAsync(factory, bookId), image => image.IsPrimary);
        Assert.Equal(imageIds[0], primary.BookImageId);
    }

    [Fact]
    public async Task ThePrimaryRemoved_HandsThePrimaryToTheNextFrontCover()
    {
        var (factory, bookId, imageIds) = await SeedAsync(
            new Image(BookImageTypeId.FrontCover, 0, true), new Image(BookImageTypeId.FrontCover, 1, false));

        await new BookImageService(factory).RemoveBookImageByIdAsync(bookId, imageIds[0], Token);

        Assert.True(Assert.Single(await ImagesAsync(factory, bookId)).IsPrimary);
    }
}
