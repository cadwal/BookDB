using System;

namespace BookDB.Logic.Import;

/// <summary>
/// One field or related list of a book already in the library that filling in what is missing gives a value. The
/// preview lists these before anything is written and the report lists those written.
/// </summary>
/// <param name="BookRowKey">The backup row of the book, which orders the list as the backup does.</param>
/// <param name="Book">The book's title, or its row key when it has none.</param>
/// <param name="Field">What is filled.</param>
/// <param name="Value">
/// The backup's value: text (a list's name too), a <see cref="decimal"/>, an <see cref="int"/>, a
/// <see cref="DateTime"/>, <c>true</c>, an <see cref="ImportFillQuantity"/>, a list of names, an
/// <see cref="ImportFillContents"/>, or a list of <see cref="ImportFillLoan"/>.
/// </param>
public sealed record ImportFill(int BookRowKey, string Book, ImportFillField Field, object Value);

/// <summary>An amount with its unit: a price with its currency code, a weight with its unit code.</summary>
public sealed record ImportFillQuantity(decimal Amount, string? Unit);

/// <summary>The volumes and chapters a book is given.</summary>
public sealed record ImportFillContents(int Volumes, int Chapters);

/// <summary>A loan a book is given: to whom, and from when, if the backup says.</summary>
public sealed record ImportFillLoan(string Borrower, DateTime? Loaned);
