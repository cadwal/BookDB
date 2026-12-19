using System.Threading;
using System.Threading.Tasks;
using BookDB.Models.Entities;
using BookDB.Models.Metadata;

namespace BookDB.Logic.Cataloguing;

public interface IBookMetadataService
{
    Task<Book?> FindBookByIsbnAsync(string isbn, CancellationToken ct = default);
    Task<Book> AddBookFromMetadataAsync(BookMetadata merged, byte[]? cover, int? collectionId, CancellationToken ct = default);
    Task UpdateBookFromMetadataAsync(int bookId, BookMetadata merged, byte[]? cover, CancellationToken ct = default);

    /// <summary>Another copy of a book already in the library: its copy count goes up by one, and nothing else changes.</summary>
    Task AddCopyAsync(int bookId, CancellationToken cancellationToken = default);

    /// <summary>
    /// <see cref="AddCopyAsync"/> for a queue item under review, marked done in the same transaction, so one scan never
    /// counts two copies. An item no longer waiting for review adds none.
    /// </summary>
    Task AddCopyForReviewedItemAsync(int bookId, int batchQueueItemId, CancellationToken cancellationToken = default);
}
