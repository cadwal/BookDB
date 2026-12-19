using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BookDB.TestSupport;

// The fixture's modelled book carries the identifying and descriptive fields no Readerware view of the owner's library showed.
public abstract partial class ReaderwareImportCases
{
    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
    private static readonly byte[] GifSignature = [0x47, 0x49, 0x46, 0x38, 0x39, 0x61];

    [Fact]
    public async Task TheModelledBooksDescriptiveFields_ComeAcrossAsWritten()
    {
        SkipUnlessAvailable();

        var result = await ImportFixtureAsync();

        Assert.Empty(result.Messages);
        await using var db = await Factory.CreateDbContextAsync(Token);
        var book = await db.Books.SingleAsync(book => book.Title == ModelledBookTitle, Token);
        Assert.Equal("Modelled book under another title", book.AltTitle);
        Assert.Equal("1234-5679", book.Issn);
        Assert.Equal("2019012345", book.Lccn);
        Assert.Equal("839.73", book.DeweyDecimal);
        Assert.Equal("839.73 MOD", book.CallNumber);
        Assert.Equal("6.50 x 1.10 x 9.30 inches", book.Dimensions);
        Assert.Equal("710L", book.LexileLevel);
    }

    [Fact]
    public async Task TheModelledBooksImages_ComeAcrossUnderTheirType_TheCoverPrimary()
    {
        SkipUnlessAvailable();

        var result = await ImportFixtureAsync();

        Assert.Empty(result.Messages);
        await using var db = await Factory.CreateDbContextAsync(Token);
        var images = await db.BookImages
            .Include(image => image.BookImageType)
            .Where(image => image.Book!.Title == ModelledBookTitle)
            .OrderBy(image => image.BookImageTypeId)
            .ToListAsync(Token);
        Assert.Equal(["Cover", "Thumbnail"], images.Select(image => image.BookImageType!.TypeName));
        Assert.Equal([true, false], images.Select(image => image.IsPrimary));
        Assert.Equal(["image/png", "image/gif"], images.Select(image => image.MimeType));
        Assert.Equal(PngSignature, images[0].ImageData.Take(PngSignature.Length));
        Assert.Equal(GifSignature, images[1].ImageData.Take(GifSignature.Length));
        Assert.Equal(2, images.Count);
    }

    [Fact]
    public async Task ABookReaderwareKeptOnlyThumbnailsFor_GetsThemAsItsCovers_TheFirstPrimary_AndNoThumbnail()
    {
        SkipUnlessAvailable();

        var result = await ImportFixtureAsync();

        Assert.Empty(result.Messages);
        await using var db = await Factory.CreateDbContextAsync(Token);
        var book = await db.Books.SingleAsync(book => book.Isbn == BookWithRealVolumeIsbn, Token);
        var images = await db.BookImages.Where(image => image.BookId == book.BookId).OrderBy(image => image.DisplayOrder).ToListAsync(Token);
        Assert.Equal([0, 0], images.Select(image => image.BookImageTypeId));
        Assert.Equal([true, false], images.Select(image => image.IsPrimary));
        Assert.Equal([0, 1], images.Select(image => image.DisplayOrder));
        Assert.All(images, image => Assert.Equal("image/png", image.MimeType));
        Assert.All(images, image => Assert.Equal(PngSignature, image.ImageData.Take(PngSignature.Length)));
        Assert.NotEqual(images[0].ImageData, images[1].ImageData);
    }

    [Fact]
    public async Task TheFixturesBookWithEveryViewFilled_ComesAcrossWithAllItsValues()
    {
        SkipUnlessAvailable();

        var result = await ImportFixtureAsync();

        Assert.Empty(result.Messages);
        await using var db = await Factory.CreateDbContextAsync(Token);
        var book = await db.Books.Include(candidate => candidate.Contributors).ThenInclude(link => link.Person)
            .SingleAsync(candidate => candidate.Isbn == BookWithRealVolumeIsbn, Token);
        Assert.Equal(("AAA", "Sub?", "10 x 20 cm", "456"), (book.AltTitle, book.Subtitle, book.Dimensions, book.LexileLevel));
        Assert.Equal(("666", "5", "8"), (book.Barcode, book.UserNumber, book.AmazonAsin));
        Assert.Equal(("7", "2", "3", "4"), (book.Issn, book.Lccn, book.DeweyDecimal, book.CallNumber));
        Assert.Equal(
            ["Fredrik Påhittad", "Bertil Prov", "Gustav Fingerad", "Hanna Hittepå"],
            book.Contributors.OrderBy(link => link.SortOrder).Select(link => link.Person!.DisplayName));
    }
}
