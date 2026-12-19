using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using BookDB.Data;
using BookDB.Data.DbContexts;
using Microsoft.EntityFrameworkCore;

namespace BookDB.Logic.Import;

/// <summary>
/// Finds the library book each backup book is, from the library as it stands before the import. First by ISBN. What
/// that leaves, by title (composed, exact) and the day it was entered, so a book whose ISBN the user corrected or added
/// is found too; there a library book answers for one backup book at most, the lowest <c>BookId</c> first, so two books
/// with one title and day each find their own. Backup books with one ISBN are one book, since a library holds an ISBN
/// once: where one of them is found, they all are.
/// </summary>
internal static class LibraryBookMatcher
{
    public static async Task<LibraryMatches> MatchAsync(BookDbContext db, IReadOnlyList<ParsedBook> books, CancellationToken ct)
    {
        var library = (await db.Books.Select(book => new { book.BookId, book.Isbn, book.Title, book.Added }).ToListAsync(ct))
            .OrderBy(book => book.BookId).ToList();
        var bookIdByIsbn = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var book in library.Where(book => !string.IsNullOrWhiteSpace(book.Isbn)))
            bookIdByIsbn.TryAdd(book.Isbn!, book.BookId);

        var bookIds = new Dictionary<int, int>();
        MatchByIsbn();

        var taken = bookIds.Values.ToHashSet();
        var untaken = library.Where(book => !taken.Contains(book.BookId))
            .GroupBy(book => TitleAndDay(book.Title, book.Added))
            .ToDictionary(group => group.Key, group => new Queue<int>(group.Select(book => book.BookId)));
        foreach (var book in books)
        {
            var hasIsbn = !string.IsNullOrWhiteSpace(book.Isbn);
            if (bookIds.ContainsKey(book.RowKey) || (hasIsbn && bookIdByIsbn.ContainsKey(book.Isbn!))) continue;
            if (book.DateEntered is not { } entered) continue;
            if (!untaken.TryGetValue(TitleAndDay(book.Title, entered), out var candidates) || !candidates.TryDequeue(out var bookId)) continue;
            bookIds.Add(book.RowKey, bookId);
            if (hasIsbn) bookIdByIsbn.Add(book.Isbn!, bookId);
        }
        MatchByIsbn();

        var isbns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var repeated = books.Where(book => !string.IsNullOrWhiteSpace(book.Isbn) && !isbns.Add(book.Isbn))
            .Select(book => book.RowKey).ToHashSet();
        return new LibraryMatches(bookIds, repeated);

        void MatchByIsbn()
        {
            foreach (var book in books)
                if (!string.IsNullOrWhiteSpace(book.Isbn) && bookIdByIsbn.TryGetValue(book.Isbn, out var bookId))
                    bookIds.TryAdd(book.RowKey, bookId);
        }
    }

    /// <summary>Both days are the stored date-only value, with no time zone applied.</summary>
    private static (string Title, DateTime Day) TitleAndDay(string title, DateTime entered) =>
        (TextNormalization.ToComposedForm(title) ?? string.Empty, entered.Date);
}

/// <summary>
/// <paramref name="BookIds"/> is the library book each backup book already in the library is, by the backup row key.
/// <paramref name="RepeatedIsbns"/> is the row key of each backup book whose ISBN an earlier one has.
/// </summary>
internal sealed record LibraryMatches(IReadOnlyDictionary<int, int> BookIds, IReadOnlySet<int> RepeatedIsbns);
