using System;

namespace BookDB.Logic.Books;

/// <summary>A book was not saved because the library's book is no longer the one the copy was read from: another
/// editor saved it since, or it was deleted.</summary>
public sealed class BookChangedElsewhereException(int bookId)
    : Exception($"Book {bookId} was changed or deleted since it was read.")
{
    public int BookId { get; } = bookId;
}
