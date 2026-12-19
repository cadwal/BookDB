using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace BookDB.Logic.Companion;

/// <summary>
/// Read-only browsing for the companion: the same search, filtering and paging the desktop list uses, over
/// whichever backend the library happens to live on.
/// </summary>
public interface ICompanionBrowseService
{
    /// <summary>
    /// An <paramref name="isbn"/> asks the "do I own this?" question and wins over the rest; an
    /// <paramref name="authorId"/> lists that person's books as an author and wins over <paramref name="search"/>.
    /// Paging is clamped server-side, so a phone need not know the limits.
    /// </summary>
    Task<BrowsePage> BrowseAsync(
        string? search,
        int? collectionId,
        string? isbn,
        int? authorId,
        int skip,
        int take,
        CancellationToken ct = default);

    /// <summary>The collections a browse query can be narrowed to, in the desktop's own order.</summary>
    Task<IReadOnlyList<BrowseCollection>> GetCollectionsAsync(CancellationToken ct = default);

    /// <summary>Everything the read-only detail view shows, or null when the book is no longer there.</summary>
    Task<BrowseDetail?> GetDetailAsync(int bookId, CancellationToken ct = default);

    /// <summary>The stored bytes of one image of a book, or null when it has none of that type.</summary>
    Task<byte[]?> GetImageAsync(int bookId, int imageTypeId, CancellationToken ct = default);
}
