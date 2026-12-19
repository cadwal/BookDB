using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using BookDB.Data;
using BookDB.Data.DbContexts;
using BookDB.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace BookDB.Logic.Import;

/// <summary>
/// The fields an import writes to a book already in the library, filling in what is missing or overwriting: which are
/// empty, what the backup has for them, and the copy. The preview plans from the backup's values and the import copies from the book it builds, both
/// through this one table, so the preview lists what the import then writes.
/// </summary>
internal static class BookFill
{
    private sealed record Field(
        ImportFillField Name, Func<Book, bool> IsEmpty, Func<ParsedBook, object?> Value, Action<Book, Book> Copy);

    private static bool Blank(string? text) => string.IsNullOrWhiteSpace(text);

    private static string? Text(string? text) => Blank(text) ? null : text;

    private static Field TextField(ImportFillField name, Func<Book, string?> get, Func<ParsedBook, string?> parsed, Action<Book, string?> set) =>
        new(name, book => Blank(get(book)), book => Text(parsed(book)), (from, to) => set(to, TextNormalization.ToComposedForm(get(from))));

    private static Field LookupField(ImportFillField name, Func<Book, int?> get, Func<ParsedBook, string?> parsedName, Action<Book, int?> set) =>
        new(name, book => get(book) is null, book => Text(parsedName(book)), (from, to) => set(to, get(from)));

    private static Field ValueField<T>(ImportFillField name, Func<Book, T?> get, Func<ParsedBook, T?> parsed, Action<Book, T?> set)
        where T : struct =>
        new(name, book => get(book) is null, book => parsed(book), (from, to) => set(to, get(from)));

    private static Field QuantityField(
        ImportFillField name, Func<Book, (decimal? Amount, string? Unit)> get, Func<ParsedBook, (decimal? Amount, string? Unit)> parsed,
        Action<Book, (decimal? Amount, string? Unit)> set) =>
        new(name, book => get(book).Amount is null,
            book => parsed(book) is { Amount: { } amount } quantity ? new ImportFillQuantity(amount, quantity.Unit) : null,
            (from, to) => set(to, get(from)));

    // In the order a book's fills are listed. A price and a weight carry their currency and unit with them: an
    // existing one keeps its own, even none. "Signed" and "buyer waiting" are only ever set.
    private static readonly Field[] Fields =
    [
        TextField(ImportFillField.Subtitle, b => b.Subtitle, p => p.Subtitle, (b, v) => b.Subtitle = v),
        TextField(ImportFillField.AltTitle, b => b.AltTitle, p => p.AltTitle, (b, v) => b.AltTitle = v),
        TextField(ImportFillField.Isbn, b => b.Isbn, p => p.Isbn, (b, v) => b.Isbn = v),
        LookupField(ImportFillField.Publisher, b => b.PublisherId, p => p.PublisherName, (b, v) => b.PublisherId = v),
        TextField(ImportFillField.PubPlace, b => b.PubPlace, p => p.PubPlace, (b, v) => b.PubPlace = v),
        TextField(ImportFillField.PubDate, b => b.PubDate, p => p.PubDate, (b, v) => b.PubDate = v),
        TextField(ImportFillField.CopyrightDate, b => b.CopyrightDate, p => p.CopyrightDate, (b, v) => b.CopyrightDate = v),
        LookupField(ImportFillField.Format, b => b.FormatId, p => p.FormatName, (b, v) => b.FormatId = v),
        LookupField(ImportFillField.Edition, b => b.EditionId, p => p.EditionName, (b, v) => b.EditionId = v),
        ValueField(ImportFillField.Pages, b => b.Pages, p => p.Pages, (b, v) => b.Pages = v),
        LookupField(ImportFillField.Language, b => b.LanguageId, p => p.LanguageName, (b, v) => b.LanguageId = v),
        LookupField(ImportFillField.Series, b => b.SeriesId, p => p.SeriesName, (b, v) => b.SeriesId = v),
        TextField(ImportFillField.SeriesNumber, b => b.SeriesNumber, p => p.SeriesNumber, (b, v) => b.SeriesNumber = v),
        LookupField(ImportFillField.Rating, b => b.RatingId, p => p.RatingName, (b, v) => b.RatingId = v),
        LookupField(ImportFillField.Condition, b => b.ConditionId, p => p.ConditionName, (b, v) => b.ConditionId = v),
        LookupField(ImportFillField.CoverCondition, b => b.CoverConditionId, p => p.CoverConditionName, (b, v) => b.CoverConditionId = v),
        LookupField(ImportFillField.Location, b => b.LocationId, p => p.LocationName, (b, v) => b.LocationId = v),
        LookupField(ImportFillField.Owner, b => b.OwnerId, p => p.OwnerName, (b, v) => b.OwnerId = v),
        LookupField(ImportFillField.Status, b => b.StatusId, p => p.StatusName, (b, v) => b.StatusId = v),
        LookupField(ImportFillField.ReadingLevel, b => b.ReadingLevelId, p => p.ReadingLevelName, (b, v) => b.ReadingLevelId = v),
        TextField(ImportFillField.Keywords, b => b.Keywords, p => p.Keywords, (b, v) => b.Keywords = v),
        TextField(ImportFillField.Comments, b => b.Comments, p => p.Comments, (b, v) => b.Comments = v),
        TextField(ImportFillField.BookInfo, b => b.BookInfo, p => p.BookInfo, (b, v) => b.BookInfo = v),
        new(ImportFillField.Signed, b => !b.Signed, p => p.Signed ? true : null, (from, to) => to.Signed = from.Signed),
        QuantityField(ImportFillField.PurchasePrice, b => (b.PurchasePrice, b.PurchaseCurrency), p => (p.PurchasePrice, p.PurchaseCurrency),
            (b, v) => (b.PurchasePrice, b.PurchaseCurrency) = v),
        LookupField(ImportFillField.PurchasePlace, b => b.PurchasePlaceId, p => p.PurchasePlaceName, (b, v) => b.PurchasePlaceId = v),
        ValueField(ImportFillField.PurchaseDate, b => b.PurchaseDate, p => p.PurchaseDate, (b, v) => b.PurchaseDate = v),
        QuantityField(ImportFillField.ListPrice, b => (b.ListPrice, b.ListPriceCurrency), p => (p.ListPrice, p.ListPriceCurrency),
            (b, v) => (b.ListPrice, b.ListPriceCurrency) = v),
        LookupField(ImportFillField.Source, b => b.SourceId, p => p.SourceName, (b, v) => b.SourceId = v),
        TextField(ImportFillField.ExternalId, b => b.ExternalId, p => p.ExternalId, (b, v) => b.ExternalId = v),
        TextField(ImportFillField.MediaLink, b => b.MediaLink, p => p.MediaLink, (b, v) => b.MediaLink = v),
        TextField(ImportFillField.AmazonAsin, b => b.AmazonAsin, p => p.AmazonAsin, (b, v) => b.AmazonAsin = v),
        ValueField(ImportFillField.DateLastRead, b => b.DateLastRead, p => p.DateLastRead, (b, v) => b.DateLastRead = v),
        TextField(ImportFillField.Barcode, b => b.Barcode, p => p.Barcode, (b, v) => b.Barcode = v),
        TextField(ImportFillField.UserNumber, b => b.UserNumber, p => p.UserNumber, (b, v) => b.UserNumber = v),
        QuantityField(ImportFillField.SalePrice, b => (b.SalePrice, b.SalePriceCurrency), p => (p.SalePrice, p.SalePriceCurrency),
            (b, v) => (b.SalePrice, b.SalePriceCurrency) = v),
        ValueField(ImportFillField.SaleDate, b => b.SaleDate, p => p.SaleDate, (b, v) => b.SaleDate = v),
        new(ImportFillField.BuyerWaiting, b => !b.BuyerWaiting, p => p.BuyerWaiting ? true : null, (from, to) => to.BuyerWaiting = from.BuyerWaiting),
        TextField(ImportFillField.Issn, b => b.Issn, p => p.Issn, (b, v) => b.Issn = v),
        TextField(ImportFillField.Lccn, b => b.Lccn, p => p.Lccn, (b, v) => b.Lccn = v),
        TextField(ImportFillField.DeweyDecimal, b => b.DeweyDecimal, p => p.DeweyDecimal, (b, v) => b.DeweyDecimal = v),
        TextField(ImportFillField.CallNumber, b => b.CallNumber, p => p.CallNumber, (b, v) => b.CallNumber = v),
        TextField(ImportFillField.Dimensions, b => b.Dimensions, p => p.Dimensions, (b, v) => b.Dimensions = v),
        QuantityField(ImportFillField.Weight, b => (b.Weight, b.WeightUnit), p => (p.Weight, p.WeightUnit),
            (b, v) => (b.Weight, b.WeightUnit) = v),
        ValueField(ImportFillField.ItemValue, b => b.ItemValue, p => p.ItemValue, (b, v) => b.ItemValue = v),
        ValueField(ImportFillField.ValuationDate, b => b.ValuationDate, p => p.ValuationDate, (b, v) => b.ValuationDate = v),
        ValueField(ImportFillField.AmazonNewValue, b => b.AmazonNewValue, p => p.AmazonNewValue, (b, v) => b.AmazonNewValue = v),
        ValueField(ImportFillField.AmazonUsedValue, b => b.AmazonUsedValue, p => p.AmazonUsedValue, (b, v) => b.AmazonUsedValue = v),
        ValueField(ImportFillField.AmazonCollectibleValue, b => b.AmazonCollectibleValue, p => p.AmazonCollectibleValue, (b, v) => b.AmazonCollectibleValue = v),
        ValueField(ImportFillField.AmazonNewCount, b => b.AmazonNewCount, p => p.AmazonNewCount, (b, v) => b.AmazonNewCount = v),
        ValueField(ImportFillField.AmazonUsedCount, b => b.AmazonUsedCount, p => p.AmazonUsedCount, (b, v) => b.AmazonUsedCount = v),
        ValueField(ImportFillField.AmazonCollectibleCount, b => b.AmazonCollectibleCount, p => p.AmazonCollectibleCount, (b, v) => b.AmazonCollectibleCount = v),
        ValueField(ImportFillField.SalesRank, b => b.SalesRank, p => p.SalesRank, (b, v) => b.SalesRank = v),
        TextField(ImportFillField.LexileLevel, b => b.LexileLevel, p => p.LexileLevel, (b, v) => b.LexileLevel = v),
    ];

    /// <summary>
    /// Fills each empty field of <paramref name="existing"/> that <paramref name="imported"/> has, the collection
    /// included, and returns those filled. Never touches a field that has a value.
    /// </summary>
    public static List<ImportFillField> FillEmpty(Book existing, Book imported)
    {
        var filled = new List<ImportFillField>();
        if (existing.CollectionId is null && imported.CollectionId is not null)
        {
            existing.CollectionId = imported.CollectionId;
            filled.Add(ImportFillField.Collection);
        }
        foreach (var field in Fields)
        {
            if (!field.IsEmpty(existing) || field.IsEmpty(imported)) continue;
            field.Copy(imported, existing);
            filled.Add(field.Name);
        }
        return filled;
    }

    /// <summary>
    /// Replaces each field of <paramref name="existing"/> that <paramref name="imported"/> has. The ISBN and the
    /// collection are the user's once they are set, and are only filled in. The copies, read count, favourite and
    /// out-of-print fields, which a backup always holds and fill-in never fills, are replaced too.
    /// </summary>
    public static void Overwrite(Book existing, Book imported)
    {
        existing.CollectionId ??= imported.CollectionId;
        foreach (var field in Fields)
        {
            if (field.IsEmpty(imported)) continue;
            if (field.Name == ImportFillField.Isbn && !field.IsEmpty(existing)) continue;
            field.Copy(imported, existing);
        }
        existing.Copies = imported.Copies;
        existing.ReadCount = imported.ReadCount;
        existing.Favorite = imported.Favorite;
        existing.OutOfPrint = imported.OutOfPrint;
    }

    public static bool IsEmpty(ImportFillField name, Book book) => Fields.First(field => field.Name == name).IsEmpty(book);

    /// <summary>The backup's value for a field <see cref="FillEmpty"/> fills; the collection's is its name.</summary>
    public static object? ValueOf(ImportFillField name, ParsedBook parsed, string collectionName) =>
        name == ImportFillField.Collection ? collectionName : Fields.First(field => field.Name == name).Value(parsed);

    /// <summary>The fields <see cref="FillEmpty"/> will fill in <paramref name="existing"/>, with the backup's values.</summary>
    public static IEnumerable<(ImportFillField Field, object Value)> PlanFields(Book existing, ParsedBook parsed, string collectionName)
    {
        if (existing.CollectionId is null)
            yield return (ImportFillField.Collection, collectionName);
        foreach (var field in Fields)
            if (field.IsEmpty(existing) && field.Value(parsed) is { } value)
                yield return (field.Name, value);
    }

    /// <summary>The name a book is listed by: its title, or its row key when it has none.</summary>
    public static string BookName(ParsedBook parsed) =>
        parsed.Title.Length > 0 ? parsed.Title : parsed.RowKey.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>The fills in the backup's book order, each book's in the order of <see cref="ImportFillField"/>.</summary>
    public static List<ImportFill> InBackupOrder(IEnumerable<ImportFill> fills, IReadOnlyList<ParsedBook> books)
    {
        var position = new Dictionary<int, int>();
        for (var i = 0; i < books.Count; i++)
            position.TryAdd(books[i].RowKey, i);
        return fills.OrderBy(fill => position.GetValueOrDefault(fill.BookRowKey, int.MaxValue)).ThenBy(fill => fill.Field).ToList();
    }
}

/// <summary>What a book already in the library has, as filling in reads it before anything is written.</summary>
internal sealed record LibraryBookState(
    Book Book, bool HasContributors, bool HasCategories, bool HasCover, bool HasThumbnail, bool HasPrimaryImage, bool HasVolumes)
{
    // EF Core sends each id as a parameter of its own, and a re-import may match the whole library: a chunk stays under
    // every engine's limit (SQLite's is 32,766).
    private const int QueryChunkSize = 500;

    public static async Task<Dictionary<int, LibraryBookState>> LoadAsync(
        BookDbContext db, IReadOnlyCollection<int> bookIds, CancellationToken ct)
    {
        var states = new Dictionary<int, LibraryBookState>();
        foreach (var chunk in bookIds.Distinct().Chunk(QueryChunkSize))
        {
            var books = await db.Books.AsNoTracking().Where(book => chunk.Contains(book.BookId)).ToListAsync(ct);
            var withContributors = (await db.BookContributors.Where(row => chunk.Contains(row.BookId))
                .Select(row => row.BookId).Distinct().ToListAsync(ct)).ToHashSet();
            var withCategories = (await db.BookCategories.Where(row => chunk.Contains(row.BookId))
                .Select(row => row.BookId).Distinct().ToListAsync(ct)).ToHashSet();
            var imagesByBook = (await db.BookImages.Where(image => chunk.Contains(image.BookId))
                .Select(image => new { image.BookId, image.BookImageTypeId, image.IsPrimary }).ToListAsync(ct))
                .ToLookup(image => image.BookId);
            var withVolumes = (await db.BookVolumes.Where(volume => chunk.Contains(volume.BookId))
                .Select(volume => volume.BookId).Distinct().ToListAsync(ct)).ToHashSet();

            foreach (var book in books)
            {
                var bookImages = imagesByBook[book.BookId];
                states[book.BookId] = new LibraryBookState(
                    book,
                    withContributors.Contains(book.BookId),
                    withCategories.Contains(book.BookId),
                    bookImages.Any(image => image.BookImageTypeId == ImportImageTypes.Cover),
                    bookImages.Any(image => image.BookImageTypeId == ImportImageTypes.Thumbnail),
                    bookImages.Any(image => image.IsPrimary),
                    withVolumes.Contains(book.BookId));
            }
        }
        return states;
    }
}

/// <summary>The image types the import writes a backup's pictures as.</summary>
internal static class ImportImageTypes
{
    public const int Cover = 0;
    public const int Thumbnail = 1;
}
