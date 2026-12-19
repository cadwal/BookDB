using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using BookDB.Data.DbContexts;
using BookDB.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace BookDB.Logic.Lookups;

/// <summary>
/// Merges one row of a named lookup into another on a context the caller owns, so the caller's transaction
/// covers it: the lookup tabs' merges and the text normalization pass share them.
/// </summary>
internal static class LookupMerges
{
    private const int BooksPerStatement = 500;

    public delegate Task MergeAsync(BookDbContext db, int sourceId, int targetId, CancellationToken cancellationToken);

    public static IReadOnlyDictionary<Type, MergeAsync> ByLookupType { get; } = new Dictionary<Type, MergeAsync>
    {
        [typeof(Collection)] = MergeCollectionsAsync,
        [typeof(Publisher)] = MergePublishersAsync,
        [typeof(Series)] = MergeSeriesAsync,
        [typeof(Location)] = MergeLocationsAsync,
        [typeof(Owner)] = MergeOwnersAsync,
        [typeof(Language)] = MergeLanguagesAsync,
        [typeof(Category)] = MergeCategoriesAsync,
        [typeof(PurchasePlace)] = MergePurchasePlacesAsync,
    };

    public static async Task MergeCollectionsAsync(BookDbContext db, int sourceId, int targetId, CancellationToken cancellationToken)
    {
        await db.Books
            .Where(b => b.CollectionId == sourceId)
            .ExecuteUpdateAsync(s => s.SetProperty(b => b.CollectionId, (int?)targetId), cancellationToken);
        await db.Collections.Where(c => c.CollectionId == sourceId).ExecuteDeleteAsync(cancellationToken);

        // The default collection follows its books.
        var source = DefaultCollectionSetting.Format(sourceId);
        var target = DefaultCollectionSetting.Format(targetId);
        await db.Settings
            .Where(setting => setting.Key == DefaultCollectionSetting.Key && setting.Value == source)
            .ExecuteUpdateAsync(s => s.SetProperty(setting => setting.Value, target), cancellationToken);
    }

    public static async Task MergePublishersAsync(BookDbContext db, int sourceId, int targetId, CancellationToken cancellationToken)
    {
        await db.Books
            .Where(b => b.PublisherId == sourceId)
            .ExecuteUpdateAsync(s => s.SetProperty(b => b.PublisherId, (int?)targetId), cancellationToken);
        await db.Publishers.Where(p => p.PublisherId == sourceId).ExecuteDeleteAsync(cancellationToken);
    }

    public static async Task MergeSeriesAsync(BookDbContext db, int sourceId, int targetId, CancellationToken cancellationToken)
    {
        await db.Books
            .Where(b => b.SeriesId == sourceId)
            .ExecuteUpdateAsync(s => s.SetProperty(b => b.SeriesId, (int?)targetId), cancellationToken);
        await db.Series.Where(p => p.SeriesId == sourceId).ExecuteDeleteAsync(cancellationToken);
    }

    public static async Task MergeLocationsAsync(BookDbContext db, int sourceId, int targetId, CancellationToken cancellationToken)
    {
        await db.Books
            .Where(b => b.LocationId == sourceId)
            .ExecuteUpdateAsync(s => s.SetProperty(b => b.LocationId, (int?)targetId), cancellationToken);
        await db.Locations.Where(l => l.LocationId == sourceId).ExecuteDeleteAsync(cancellationToken);
    }

    public static async Task MergeOwnersAsync(BookDbContext db, int sourceId, int targetId, CancellationToken cancellationToken)
    {
        await db.Books
            .Where(b => b.OwnerId == sourceId)
            .ExecuteUpdateAsync(s => s.SetProperty(b => b.OwnerId, (int?)targetId), cancellationToken);
        await db.Owners.Where(o => o.OwnerId == sourceId).ExecuteDeleteAsync(cancellationToken);
    }

    public static async Task MergeLanguagesAsync(BookDbContext db, int sourceId, int targetId, CancellationToken cancellationToken)
    {
        await db.Books
            .Where(b => b.LanguageId == sourceId)
            .ExecuteUpdateAsync(s => s.SetProperty(b => b.LanguageId, (int?)targetId), cancellationToken);
        await db.Languages.Where(l => l.LanguageId == sourceId).ExecuteDeleteAsync(cancellationToken);
    }

    public static async Task MergeCategoriesAsync(BookDbContext db, int sourceId, int targetId, CancellationToken cancellationToken)
    {
        // A book already in the target keeps its one row, so the source's row for it goes first. Read, not joined in the
        // delete: MySQL refuses a delete that reads its own table. In chunks: EF Core sends each id as a parameter.
        var inBoth = await db.BookCategories
            .Where(bookCategory => bookCategory.CategoryId == sourceId
                && db.BookCategories.Any(target => target.CategoryId == targetId && target.BookId == bookCategory.BookId))
            .Select(bookCategory => bookCategory.BookId)
            .ToListAsync(cancellationToken);
        foreach (var chunk in inBoth.Chunk(BooksPerStatement))
            await db.BookCategories
                .Where(bookCategory => bookCategory.CategoryId == sourceId && chunk.Contains(bookCategory.BookId))
                .ExecuteDeleteAsync(cancellationToken);
        await db.BookCategories
            .Where(bookCategory => bookCategory.CategoryId == sourceId)
            .ExecuteUpdateAsync(s => s.SetProperty(bookCategory => bookCategory.CategoryId, targetId), cancellationToken);
        await db.Categories.Where(c => c.CategoryId == sourceId).ExecuteDeleteAsync(cancellationToken);
    }

    public static async Task MergePurchasePlacesAsync(BookDbContext db, int sourceId, int targetId, CancellationToken cancellationToken)
    {
        await db.Books
            .Where(b => b.PurchasePlaceId == sourceId)
            .ExecuteUpdateAsync(s => s.SetProperty(b => b.PurchasePlaceId, (int?)targetId), cancellationToken);
        await db.PurchasePlaces.Where(p => p.PurchasePlaceId == sourceId).ExecuteDeleteAsync(cancellationToken);
    }
}
