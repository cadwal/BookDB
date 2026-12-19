using System;

namespace BookDB.Logic.Books;

/// <summary>A book was not saved because another book in the library has its ISBN.</summary>
public sealed class DuplicateIsbnException(string isbn, Exception innerException)
    : Exception($"Another book has the ISBN {isbn}.", innerException)
{
    public string Isbn { get; } = isbn;
}
