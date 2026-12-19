using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using BookDB.Data;
using BookDB.Data.DbContexts;
using BookDB.Data.Interceptors;
using BookDB.Models;
using BookDB.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace BookDB.Logic.Books;

public sealed class BookService : IBookService
{
    private readonly IDbContextFactory<BookDbContext> _factory;

    public record BookListRow(
        int BookId,
        string Title,
        string? AuthorDisplay,
        string? SeriesDisplay,
        string? PublisherName,
        string? Year,
        string? FormatName,
        bool HasCoverImage,
        int? FormatId,
        int? SeriesId,
        int? PublisherId,
        int? LanguageId,
        int? RatingId,
        int? StatusId,
        int? LocationId,
        int? OwnerId,
        IReadOnlyList<int> AuthorPersonIds,
        IReadOnlyList<int> CategoryIds,
        string? RatingDisplay,
        string? StatusDisplay,
        int? CollectionId,
        string? Isbn,
        bool HasDuplicateImageTypes,
        bool IsLoaned,
        bool IsOverdue,
        string? LoanedToName);

    public BookService(IDbContextFactory<BookDbContext> factory)
    {
        _factory = factory;
    }

    // The name the list's Loaned to column shows for a book: the borrower of its earliest open loan (lowest LoanId),
    // composed exactly as the activeLoans projection in GetBooksAsync composes it and picked by the same rule, so a
    // sort on it follows what the user reads. Change one, change both. A book can carry two open loans (a Readerware
    // backup that lent two copies); LoanService checks in that same earliest one first.
    //
    // It is an Expression, not a Func, and must stay one: EF translates it into a correlated scalar subquery inside
    // the page's single SELECT (SELECT … FROM Loan JOIN Borrower WHERE Loan.BookId = Book.BookId AND ReturnedDate IS
    // NULL LIMIT 1). A Func would not translate, and evaluating it per row would be one query per book.
    // The subquery runs once per book in the filtered set, before the page is cut, so it relies on IX_Loan_BookId
    // to seek, not scan, the Loan table.
    //
    // A book on no loan gets NULL, which each engine orders by its own rule (SQLite and MySQL first when ascending,
    // PostgreSQL last), as for every other nullable sort column.
    private static Expression<Func<Book, string?>> ActiveBorrowerName(BookDbContext dbContext) =>
        b => dbContext.Loans
            .Where(l => l.BookId == b.BookId && l.ReturnedDate == null)
            .OrderBy(l => l.LoanId)
            .Select(l => (l.Borrower!.FirstName ?? "") + (l.Borrower.LastName != null ? " " + l.Borrower.LastName : ""))
            .FirstOrDefault();

    private static BookListRow MapToListRow(
        Book b,
        HashSet<int> coverSet,
        HashSet<int> duplicateTypeSet,
        Dictionary<int, (string DisplayName, DateTime? DueDate)> loanDict)
    {
        var isLoaned = loanDict.TryGetValue(b.BookId, out var loan);
        return new(
            b.BookId,
            b.Title,
            string.Join(", ", b.Contributors
                .Where(c => c.ContributorRole?.Code == "Author")
                .OrderBy(c => c.SortOrder).ThenBy(c => c.BookContributorId)
                .Select(c => c.Person?.DisplayName ?? string.Empty)),
            b.Series != null ? $"{b.Series.Name} #{SeriesNumberText.ForDisplay(b.SeriesNumber)}" : null,
            b.Publisher?.Name,
            b.PubDate,
            b.Format?.Name,
            coverSet.Contains(b.BookId),
            b.FormatId,
            b.SeriesId,
            b.PublisherId,
            b.LanguageId,
            b.RatingId,
            b.StatusId,
            b.LocationId,
            b.OwnerId,
            b.Contributors
                .Where(c => c.ContributorRole?.Code == "Author" && c.PersonId != 0)
                .Select(c => c.PersonId)
                .ToList(),
            b.Categories
                .Select(c => c.CategoryId)
                .ToList(),
            b.Rating?.Name,
            b.Status?.Name,
            b.CollectionId,
            b.Isbn,
            duplicateTypeSet.Contains(b.BookId),
            isLoaned,
            isLoaned && loan.DueDate.HasValue && loan.DueDate.Value.Date < DateTime.UtcNow.Date,
            isLoaned ? loan.DisplayName : null
        );
    }

    // ---------------------------------------------------------------------------
    // CRUD
    // ---------------------------------------------------------------------------

    public async Task<Book> AddBookAsync(Book book, CancellationToken ct = default)
    {
        var now = StoredNow();
        book.Added = now;
        book.Updated = now;
        await using var dbContext = await _factory.CreateDbContextAsync(ct);
        dbContext.Books.Add(book);
        await dbContext.SaveChangesAsync(ct);
        return book;
    }

    private static async Task<Person> CreatePersonAsync(
        BookDbContext db, string displayName, CancellationToken ct)
    {
        displayName = PersonNameHelper.DeriveDisplayName(displayName);
        var sortName = PersonNameHelper.DeriveSortName(displayName);
        var person = new Person { DisplayName = displayName, SortName = sortName };
        db.People.Add(person);
        await db.SaveChangesAsync(ct);
        return person;
    }

    private static readonly Regex _roleSuffixRegex = new(@"\s*[\(\[]\s*(?<role>[^\)\]]+?)\s*[\)\]]\s*$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static IEnumerable<(string Name, string? RoleHint)> ExpandAuthorNames(IReadOnlyList<string> raw)
    {
        foreach (var entry in raw)
        {
            foreach (var fragment in PersonNameHelper.SplitSquished(entry))
            {
                var (name, roleHint) = ParseNameAndRoleHint(fragment);
                if (!string.IsNullOrEmpty(name))
                    yield return (name, roleHint);
            }
        }
    }

    private static (string Name, string? RoleHint) ParseNameAndRoleHint(string fragment)
    {
        if (string.IsNullOrWhiteSpace(fragment))
            return (string.Empty, null);

        var trimmed = fragment.Trim();
        var match = _roleSuffixRegex.Match(trimmed);
        if (match.Success)
        {
            var rawName = trimmed[..match.Index].Trim();
            var roleHint = match.Groups["role"].Value.Trim();
            return (PersonNameHelper.DeriveDisplayName(rawName), string.IsNullOrWhiteSpace(roleHint) ? null : roleHint);
        }

        return (PersonNameHelper.DeriveDisplayName(trimmed), null);
    }

    private static ContributorRole? ResolveContributorRoleHint(
        string? roleHint,
        IEnumerable<ContributorRole> roles)
    {
        if (string.IsNullOrWhiteSpace(roleHint))
            return null;

        return roles.FirstOrDefault(r => string.Equals(r.Code, roleHint, StringComparison.OrdinalIgnoreCase))
            ?? roles.FirstOrDefault(r => string.Equals(r.DisplayName, roleHint, StringComparison.OrdinalIgnoreCase));
    }

    public async Task<Book> AddBookWithContributorsAsync(
        Book book,
        IReadOnlyList<string> authorNames,
        CancellationToken ct = default)
    {
        book.Added = StoredNow();
        book.Updated = book.Added;
        var givenId = book.BookId;
        await _factory.InTransactionAsync(async dbContext =>
        {
            // A retried attempt adds the book again, without the key the rolled-back one gave it, and without the credits
            // and people it added: they hang on the book, with the keys the rollback took back.
            book.BookId = givenId;
            book.Contributors.Clear();
            dbContext.Books.Add(book);
            await dbContext.SaveChangesAsync(ct);

            if (authorNames.Count == 0) return;

            var contributorRoles = await dbContext.ContributorRoles
                .AsNoTracking()
                .ToListAsync(ct);
            var authorRole = contributorRoles
                .First(r => r.Code == "Author");

            int i = 0;
            foreach (var (name, roleHint) in ExpandAuthorNames(authorNames))
            {
                var person = await PersonQueries.FindByDisplayNameAsync(dbContext, name, ct)
                    ?? await CreatePersonAsync(dbContext, name, ct);

                var resolvedRole = ResolveContributorRoleHint(roleHint, contributorRoles);
                var roleId = resolvedRole?.ContributorRoleId ?? authorRole.ContributorRoleId;

                dbContext.BookContributors.Add(new BookContributor
                {
                    BookId = book.BookId,
                    PersonId = person.PersonId,
                    ContributorRoleId = roleId,
                    SortOrder = i++
                });
            }
            await dbContext.SaveChangesAsync(ct);
        }, ct);
        return book;
    }

    public Task UpdateBookContributorsAsync(
        int bookId,
        IReadOnlyList<ContributorEntry> contributors,
        CancellationToken ct = default) =>
        _factory.InTransactionAsync(async dbContext =>
        {
            var existing = await dbContext.BookContributors
                .Where(bc => bc.BookId == bookId)
                .ToListAsync(ct);
            dbContext.BookContributors.RemoveRange(existing);

            int sortIndex = 0;
            foreach (var contributor in contributors)
            {
                if (string.IsNullOrWhiteSpace(contributor.PersonName) || contributor.RoleId is not { } roleId)
                    continue;

                var trimmed = contributor.PersonName.Trim();
                // The person may have been merged away or deleted since the editor opened; the name decides then.
                var person = (contributor.PersonId is { } personId ? await dbContext.People.FindAsync([personId], ct) : null)
                    ?? await PersonQueries.FindByDisplayNameAsync(dbContext, trimmed, ct)
                    ?? await CreatePersonAsync(dbContext, trimmed, ct);

                dbContext.BookContributors.Add(new BookContributor
                {
                    BookId = bookId,
                    PersonId = person.PersonId,
                    ContributorRoleId = roleId,
                    SortOrder = sortIndex
                });
                sortIndex++;
            }
            await dbContext.SaveChangesAsync(ct);
        }, ct);

    public Task UpdateBookCategoriesAsync(int bookId, IReadOnlyList<int> categoryIds, CancellationToken ct = default) =>
        _factory.InTransactionAsync(async dbContext =>
        {
            await dbContext.BookCategories
                .Where(bc => bc.BookId == bookId)
                .ExecuteDeleteAsync(ct);
            foreach (var catId in categoryIds)
            {
                dbContext.BookCategories.Add(new BookCategory { BookId = bookId, CategoryId = catId });
            }
            await dbContext.SaveChangesAsync(ct);
        }, ct);

    public async Task<IReadOnlyList<Person>> GetPeopleAsync(CancellationToken ct = default)
    {
        await using var dbContext = await _factory.CreateDbContextAsync(ct);
        return await dbContext.People
            .AsNoTracking()
            .OrderBy(p => p.SortName)
            .ThenBy(p => p.PersonId)
            .ToListAsync(ct);
    }

    public async Task<Book?> GetBookByIdAsync(int bookId, CancellationToken ct = default)
    {
        await using var dbContext = await _factory.CreateDbContextAsync(ct);
        return await dbContext.Books
            .AsTracking()
            .Include(b => b.Collection)
            .Include(b => b.Publisher)
            .Include(b => b.Format)
            .Include(b => b.Edition)
            .Include(b => b.Language)
            .Include(b => b.Series)
            .Include(b => b.Rating)
            .Include(b => b.Condition)
            .Include(b => b.Location)
            .Include(b => b.Owner)
            .Include(b => b.Status)
            .Include(b => b.PurchasePlace)
            .Include(b => b.Source)
            .Include(b => b.ReadingLevel)
            .Include(b => b.Contributors).ThenInclude(bc => bc.Person)
            .Include(b => b.Contributors).ThenInclude(bc => bc.ContributorRole)
            .Include(b => b.Categories).ThenInclude(bc => bc.Category)
            .Include(b => b.Images)
            // Multiple collection includes — split into separate queries to avoid a cartesian explosion.
            .AsSplitQuery()
            .SingleOrDefaultAsync(b => b.BookId == bookId, ct);
    }

    public async Task<IReadOnlyList<BookVolume>> GetBookContentsAsync(int bookId, CancellationToken ct = default)
    {
        await using var dbContext = await _factory.CreateDbContextAsync(ct);
        return await dbContext.BookVolumes
            .Where(volume => volume.BookId == bookId)
            .Include(volume => volume.Chapters.OrderBy(chapter => chapter.ChapterNumber))
                .ThenInclude(chapter => chapter.Contributors.OrderBy(link => link.BookChapterContributorId))
                .ThenInclude(link => link.Person)
            .Include(volume => volume.Chapters)
                .ThenInclude(chapter => chapter.Contributors)
                .ThenInclude(link => link.ContributorRole)
            .OrderBy(volume => volume.VolumeNumber)
            .AsSplitQuery()
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<BookListRow>> GetBooksForCollectionsAsync(
        IReadOnlySet<int> collectionIds,
        CancellationToken ct = default)
    {
        await using var dbContext = await _factory.CreateDbContextAsync(ct);
        // An empty selection means no collection filter (show all); a non-empty one scopes to it.
        IQueryable<Book> source = collectionIds is { Count: > 0 }
            ? dbContext.Books.Where(CollectionFilter.Predicate(collectionIds))
            : dbContext.Books;
        var books = await source
            .Include(b => b.Publisher)
            .Include(b => b.Format)
            .Include(b => b.Series)
            .Include(b => b.Language)
            .Include(b => b.Rating)
            .Include(b => b.Status)
            .Include(b => b.Location)
            .Include(b => b.Owner)
            .Include(b => b.Contributors).ThenInclude(bc => bc.ContributorRole)
            .Include(b => b.Contributors).ThenInclude(bc => bc.Person)
            .Include(b => b.Categories)
            // Multiple collection includes — split into separate queries to avoid a cartesian explosion.
            .AsSplitQuery()
            .ToListAsync(ct);

        // Check cover presence via a separate ID-only query to avoid loading BLOB data
        var bookIds = books.Select(b => b.BookId).ToList();
        var booksWithCovers = await dbContext.BookImages
            .Where(bi => bookIds.Contains(bi.BookId))
            .Select(bi => bi.BookId)
            .Distinct()
            .ToListAsync(ct);
        var coverSet = new HashSet<int>(booksWithCovers);

        var duplicateTypeBookIds = await dbContext.BookImages
            .Where(bi => bookIds.Contains(bi.BookId))
            .GroupBy(bi => new { bi.BookId, bi.BookImageTypeId })
            .Where(g => g.Count() > 1)
            .Select(g => g.Key.BookId)
            .Distinct()
            .ToListAsync(ct);
        var duplicateTypeSet = new HashSet<int>(duplicateTypeBookIds);

        var emptyLoanDict = new Dictionary<int, (string DisplayName, DateTime? DueDate)>();
        return books.Select(b => MapToListRow(b, coverSet, duplicateTypeSet, emptyLoanDict)).ToList();
    }

    /// <summary>
    /// Every book the list's collections, search, facets and loaned-out filter select, in one unpaged query.
    /// </summary>
    public async Task<IReadOnlyList<(int BookId, string Title, string? Isbn)>> GetFilteredBookIdentitiesAsync(
        IReadOnlySet<int>? collectionIds,
        IReadOnlyList<int>? searchBookIds,
        Dictionary<string, HashSet<int>>? facetFilters,
        bool isLoanedOut = false,
        CancellationToken ct = default)
    {
        await using var dbContext = await _factory.CreateDbContextAsync(ct);

        IQueryable<Book> query = dbContext.Books;
        if (collectionIds is { Count: > 0 })
            query = query.Where(CollectionFilter.Predicate(collectionIds));
        query = ApplyViewFilters(dbContext, query, searchBookIds, facetFilters, isLoanedOut);

        var rows = await query
            .OrderBy(b => b.Title).ThenBy(b => b.BookId)
            .Select(b => new { b.BookId, b.Title, b.Isbn })
            .ToListAsync(ct);
        return rows.Select(r => (r.BookId, r.Title, r.Isbn)).ToList();
    }

    private static IQueryable<Book> ApplyViewFilters(
        BookDbContext dbContext,
        IQueryable<Book> query,
        IReadOnlyList<int>? searchBookIds,
        Dictionary<string, HashSet<int>>? facetFilters,
        bool isLoanedOut)
    {
        // A non-null but empty list means the search matched nothing — filter to zero
        // rows rather than skipping the filter (null = no search active = show all).
        if (searchBookIds != null)
            query = query.Where(b => searchBookIds.Contains(b.BookId));

        if (facetFilters is { Count: > 0 })
        {
            foreach (var (key, ids) in facetFilters)
            {
                if (ids.Count == 0) continue;
                query = key switch
                {
                    "Format"    => query.Where(b => b.FormatId != null && ids.Contains(b.FormatId.Value)),
                    "Series"    => query.Where(b => b.SeriesId != null && ids.Contains(b.SeriesId.Value)),
                    "Publisher" => query.Where(b => b.PublisherId != null && ids.Contains(b.PublisherId.Value)),
                    "Language"  => query.Where(b => b.LanguageId != null && ids.Contains(b.LanguageId.Value)),
                    "Rating"    => query.Where(b => b.RatingId != null && ids.Contains(b.RatingId.Value)),
                    "Status"    => query.Where(b => b.StatusId != null && ids.Contains(b.StatusId.Value)),
                    "Location"  => query.Where(b => b.LocationId != null && ids.Contains(b.LocationId.Value)),
                    "Owner"     => query.Where(b => b.OwnerId != null && ids.Contains(b.OwnerId.Value)),
                    "Author"    => query.Where(b => b.Contributors.Any(c => c.ContributorRole != null && c.ContributorRole.Code == "Author" && ids.Contains(c.PersonId))),
                    "Category"  => query.Where(b => b.Categories.Any(c => ids.Contains(c.CategoryId))),
                    _           => query  // unknown facet key — no-op; EF Core parameterizes all values
                };
            }
        }

        // An EXISTS subquery correlated on the book, in the same SELECT, seeking IX_Loan_BookId per book.
        if (isLoanedOut)
            query = query.Where(b => dbContext.Loans.Any(l => l.BookId == b.BookId && l.ReturnedDate == null));

        return query;
    }

    /// <summary>
    /// Returns a paginated, filtered, sorted page of books with filtered and grand totals.
    /// All filtering and sorting happens in SQL. searchBookIds is applied as an IN clause;
    /// note SQLite SQLITE_MAX_VARIABLE_NUMBER is 32766, so callers should not exceed that limit.
    /// </summary>
    public async Task<(IReadOnlyList<BookListRow> Books, int FilteredTotal, int GrandTotal)> GetBooksAsync(
        IReadOnlySet<int>? collectionIds,
        IReadOnlyList<int>? searchBookIds,
        Dictionary<string, HashSet<int>>? facetFilters,
        string? sortColumn,
        bool sortAscending,
        int skip,
        int take,
        bool isLoanedOut = false,
        CancellationToken ct = default)
    {
        // Guard against negative skip/take and unreasonable page sizes
        skip = Math.Max(0, skip);
        take = Math.Clamp(take, 1, 1000);

        await using var dbContext = await _factory.CreateDbContextAsync(ct);

        // Base collection query
        IQueryable<Book> query = dbContext.Books;
        if (collectionIds is { Count: > 0 })
            query = query.Where(CollectionFilter.Predicate(collectionIds));

        // GrandTotal is collection-scoped count without search/facet filters
        var grandTotal = await query.CountAsync(ct);

        query = ApplyViewFilters(dbContext, query, searchBookIds, facetFilters, isLoanedOut);

        // FilteredTotal is after search + facet filters but before pagination
        var filteredTotal = await query.CountAsync(ct);

        // Apply sort in SQL before pagination
        var sorted = (sortColumn, sortAscending) switch
        {
            ("Title", true)          => query.OrderBy(b => b.Title),
            ("Title", false)         => query.OrderByDescending(b => b.Title),
            ("AuthorDisplay", true)  => query.OrderBy(b => b.Contributors
                .Where(c => c.ContributorRole != null && c.ContributorRole.Code == "Author")
                .OrderBy(c => c.SortOrder).ThenBy(c => c.BookContributorId)
                .Select(c => c.Person != null ? c.Person.DisplayName : null)
                .FirstOrDefault()),
            ("AuthorDisplay", false) => query.OrderByDescending(b => b.Contributors
                .Where(c => c.ContributorRole != null && c.ContributorRole.Code == "Author")
                .OrderBy(c => c.SortOrder).ThenBy(c => c.BookContributorId)
                .Select(c => c.Person != null ? c.Person.DisplayName : null)
                .FirstOrDefault()),
            ("SeriesDisplay", true)  => query.OrderBy(b => b.Series != null ? b.Series.Name : null),
            ("SeriesDisplay", false) => query.OrderByDescending(b => b.Series != null ? b.Series.Name : null),
            ("PublisherName", true)  => query.OrderBy(b => b.Publisher != null ? b.Publisher.Name : null),
            ("PublisherName", false) => query.OrderByDescending(b => b.Publisher != null ? b.Publisher.Name : null),
            ("Year", true)           => query.OrderBy(b => b.PubDate),
            ("Year", false)          => query.OrderByDescending(b => b.PubDate),
            ("FormatName", true)     => query.OrderBy(b => b.Format != null ? b.Format.Name : null),
            ("FormatName", false)    => query.OrderByDescending(b => b.Format != null ? b.Format.Name : null),
            // Most books are on no loan, so most rows tie on NULL; the title sorts them as the default sort does.
            ("LoanedToName", true)   => query.OrderBy(ActiveBorrowerName(dbContext)).ThenBy(b => b.Title),
            ("LoanedToName", false)  => query.OrderByDescending(ActiveBorrowerName(dbContext)).ThenBy(b => b.Title),
            _                        => query.OrderBy(b => b.Title)
        };
        // Rows that tie have no order of their own: without a unique key last, Skip/Take can show a book on two pages
        // and another on none (MySQL and PostgreSQL do).
        query = sorted.ThenBy(b => b.BookId);

        // Apply pagination
        query = query.Skip(skip).Take(take);

        // Load page with navigation properties — use Include-based loading and map in memory
        // (string.Join and complex projections in EF Core Select may not translate to SQL)
        var books = await query
            .Include(b => b.Publisher)
            .Include(b => b.Format)
            .Include(b => b.Series)
            .Include(b => b.Language)
            .Include(b => b.Rating)
            .Include(b => b.Status)
            .Include(b => b.Location)
            .Include(b => b.Owner)
            .Include(b => b.Contributors).ThenInclude(bc => bc.ContributorRole)
            .Include(b => b.Contributors).ThenInclude(bc => bc.Person)
            .Include(b => b.Categories)
            // Multiple collection includes — split into separate queries to avoid a cartesian explosion.
            .AsSplitQuery()
            .ToListAsync(ct);

        // Check cover presence via ID-only query to avoid loading BLOB data
        var bookIds = books.Select(b => b.BookId).ToList();
        var booksWithCovers = await dbContext.BookImages
            .Where(bi => bookIds.Contains(bi.BookId))
            .Select(bi => bi.BookId)
            .Distinct()
            .ToListAsync(ct);
        var coverSet = new HashSet<int>(booksWithCovers);

        var duplicateTypeBookIds = await dbContext.BookImages
            .Where(bi => bookIds.Contains(bi.BookId))
            .GroupBy(bi => new { bi.BookId, bi.BookImageTypeId })
            .Where(g => g.Count() > 1)
            .Select(g => g.Key.BookId)
            .Distinct()
            .ToListAsync(ct);
        var duplicateTypeSet = new HashSet<int>(duplicateTypeBookIds);

        // One query for the page's open loans; a book with two copies out shows its earliest, as ActiveBorrowerName
        // sorts it.
        var activeLoans = await dbContext.Loans
            .Where(l => bookIds.Contains(l.BookId) && l.ReturnedDate == null)
            .Select(l => new {
                l.LoanId,
                l.BookId,
                DisplayName = (l.Borrower!.FirstName ?? "") + (l.Borrower.LastName != null ? " " + l.Borrower.LastName : ""),
                l.DueDate
            })
            .ToListAsync(ct);
        var loanDict = activeLoans
            .OrderBy(l => l.LoanId)
            .GroupBy(l => l.BookId)
            .ToDictionary(group => group.Key, group => (group.First().DisplayName, group.First().DueDate));

        var rows = books.Select(b => MapToListRow(b, coverSet, duplicateTypeSet, loanDict)).ToList();

        return (rows, filteredTotal, grandTotal);
    }

    // Whole microseconds, as every engine stores them: a book keeps the time it was written with, which a later save of it
    // is checked against.
    private static DateTime StoredNow()
    {
        var now = DateTime.UtcNow;
        return now.AddTicks(-(now.Ticks % 10));
    }

    public async Task UpdateBookAsync(Book book, CancellationToken ct = default)
    {
        // Every column of the copy is written, so a copy older than the library would write another save's changes back.
        var readUpdated = book.Updated;
        book.Updated = StoredNow();

        // Null out reference navigations before Attach. EF Core relationship fix-up during
        // Attach can override FK values with the stale navigation's PK, reverting any FK
        // changes made by the caller (e.g. changing Publisher). The caller reloads CurrentBook
        // immediately after this call, so these mutations are harmless.
        book.Collection = null;
        book.Publisher = null;
        book.Format = null;
        book.Edition = null;
        book.Language = null;
        book.Series = null;
        book.Rating = null;
        book.Condition = null;
        book.CoverCondition = null;
        book.Location = null;
        book.Owner = null;
        book.Status = null;
        book.PurchasePlace = null;
        book.Source = null;
        book.ReadingLevel = null;

        try
        {
            await _factory.InTransactionAsync(async dbContext =>
            {
                // The row is held from this read to the commit (SQLite's transaction holds the write lock from its
                // start), so no other save lands between the check and the write.
                // Times are compared, not the stored text, which SQLite's V004 left as it was where it had no known form.
                var storedUpdated = await dbContext.Books
                    .Where(stored => stored.BookId == book.BookId)
                    .Select(stored => (DateTime?)stored.Updated)
                    .ForUpdate()
                    .FirstOrDefaultAsync(ct);
                // A retry after a commit whose acknowledgement was lost finds this save's own time: it is written.
                if (storedUpdated == book.Updated)
                    return;
                if (storedUpdated != readUpdated)
                    throw new BookChangedElsewhereException(book.BookId);

                dbContext.Books.Attach(book);
                var entry = dbContext.Entry(book);
                foreach (var prop in entry.Properties)
                {
                    if (prop.Metadata.Name != nameof(Book.BookId) && prop.Metadata.Name != nameof(Book.Added))
                        prop.IsModified = true;
                }
                await dbContext.SaveChangesAsync(ct);
            }, ct);
        }
        catch (DbUpdateException ex) when (!string.IsNullOrEmpty(book.Isbn))
        {
            // Asked of the library, since each engine words a broken unique index its own way.
            await using var check = await _factory.CreateDbContextAsync(ct);
            if (await check.Books.AnyAsync(other => other.Isbn == book.Isbn && other.BookId != book.BookId, ct))
                throw new DuplicateIsbnException(book.Isbn, ex);
            throw;
        }
    }

    public Task DeleteBooksAsync(IReadOnlyList<int> bookIds, CancellationToken ct = default) =>
        _factory.InTransactionAsync(async dbContext =>
        {
            // Loan.BookId is ON DELETE RESTRICT (loan history is protected from cascade), so its rows
            // must be removed explicitly before the book, or the DELETE fails the FK constraint.
            await dbContext.Loans
                .Where(l => bookIds.Contains(l.BookId))
                .ExecuteDeleteAsync(ct);
            await dbContext.Books
                .Where(b => bookIds.Contains(b.BookId))
                .ExecuteDeleteAsync(ct);
        }, ct);

    // A duplicate is a template for another record: it copies every column but those naming the original record,
    // that copy's own history and the market snapshot tied to the cleared identifiers. Title, copies and the
    // timestamps are set for the duplicate itself. A column added later is copied unless it is named here.
    internal static readonly IReadOnlySet<string> NotCopiedOnDuplicate = new HashSet<string>(StringComparer.Ordinal)
    {
        nameof(Book.Isbn), nameof(Book.Barcode), nameof(Book.UserNumber), nameof(Book.AmazonAsin), nameof(Book.ExternalId),
        nameof(Book.ReadCount), nameof(Book.DateLastRead), nameof(Book.SalePrice), nameof(Book.SalePriceCurrency),
        nameof(Book.SaleDate), nameof(Book.BuyerWaiting), nameof(Book.ItemValue), nameof(Book.ValuationDate),
        nameof(Book.AmazonNewValue), nameof(Book.AmazonUsedValue), nameof(Book.AmazonCollectibleValue),
        nameof(Book.AmazonNewCount), nameof(Book.AmazonUsedCount), nameof(Book.AmazonCollectibleCount), nameof(Book.SalesRank),
        nameof(Book.Title), nameof(Book.Copies), nameof(Book.Added), nameof(Book.Updated),
    };

    // The row a copy belongs to is the duplicate's own, and a chapter's read count is that copy's history, as the book's is.
    private static readonly IReadOnlySet<string> NotCopiedWithContents = new HashSet<string>(StringComparer.Ordinal)
    {
        nameof(BookVolume.BookId), nameof(BookChapter.BookVolumeId), nameof(BookChapterContributor.BookChapterId),
        nameof(BookChapter.ReadCount),
    };

    // An image's row is the duplicate's own, and it is added with the duplicate.
    private static readonly IReadOnlySet<string> NotCopiedWithImages = new HashSet<string>(StringComparer.Ordinal)
    {
        nameof(BookImage.BookId), nameof(BookImage.Added),
    };

    public async Task<Book> DuplicateBookAsync(int bookId, string? titlePrefix = null, CancellationToken ct = default)
    {
        var original = await GetBookByIdAsync(bookId, ct)
            ?? throw new InvalidOperationException($"Book {bookId} not found.");
        var contents = await GetBookContentsAsync(bookId, ct);

        await using var dbContext = await _factory.CreateDbContextAsync(ct);
        var duplicate = CopyColumns(dbContext, original, NotCopiedOnDuplicate);
        duplicate.Title = titlePrefix + original.Title;
        duplicate.Copies = 1;
        duplicate.Added = StoredNow();
        duplicate.Updated = duplicate.Added;

        foreach (var contributor in original.Contributors)
        {
            duplicate.Contributors.Add(new BookContributor
            {
                PersonId = contributor.PersonId,
                ContributorRoleId = contributor.ContributorRoleId,
                SortOrder = contributor.SortOrder
            });
        }

        foreach (var category in original.Categories)
            duplicate.Categories.Add(new BookCategory { CategoryId = category.CategoryId });

        foreach (var image in original.Images)
        {
            var imageCopy = CopyColumns(dbContext, image, NotCopiedWithImages);
            imageCopy.Added = duplicate.Added;
            duplicate.Images.Add(imageCopy);
        }
        dbContext.Books.Add(duplicate);

        foreach (var volume in contents)
        {
            var volumeCopy = CopyColumns(dbContext, volume, NotCopiedWithContents);
            volumeCopy.Book = duplicate;
            foreach (var chapter in volume.Chapters)
            {
                var chapterCopy = CopyColumns(dbContext, chapter, NotCopiedWithContents);
                foreach (var contributor in chapter.Contributors)
                    chapterCopy.Contributors.Add(CopyColumns(dbContext, contributor, NotCopiedWithContents));
                volumeCopy.Chapters.Add(chapterCopy);
            }
            dbContext.BookVolumes.Add(volumeCopy);
        }

        // One save, so a failure leaves no half duplicate.
        await dbContext.SaveChangesAsync(ct);
        return duplicate;
    }

    private static TEntity CopyColumns<TEntity>(BookDbContext dbContext, TEntity original, IReadOnlySet<string> notCopied)
        where TEntity : class, new()
    {
        var copy = new TEntity();
        foreach (var property in dbContext.Model.FindEntityType(typeof(TEntity))!.GetProperties())
        {
            if (!property.IsKey() && property.PropertyInfo is { } column && !notCopied.Contains(property.Name))
                column.SetValue(copy, column.GetValue(original));
        }
        return copy;
    }

    // ---------------------------------------------------------------------------
    // Bulk Edit
    // ---------------------------------------------------------------------------

    private async Task BulkSetPropertyAsync<T>(
        IReadOnlyList<int> bookIds,
        Expression<Func<Book, T?>> selector,
        T? value,
        CancellationToken ct)
    {
        if (bookIds.Count == 0) return;
        await using var dbContext = await _factory.CreateDbContextAsync(ct);
        await dbContext.Books
            .Where(b => bookIds.Contains(b.BookId))
            .ExecuteUpdateAsync(s => s
                .SetProperty(selector, value)
                .SetProperty(b => b.Updated, DateTime.UtcNow), ct);
    }

    public Task BulkSetStatusAsync(IReadOnlyList<int> bookIds,
        int? newStatusId, CancellationToken ct = default)
        => BulkSetPropertyAsync(bookIds, b => b.StatusId, newStatusId, ct);

    public Task BulkSetLocationAsync(IReadOnlyList<int> bookIds,
        int? newLocationId, CancellationToken ct = default)
        => BulkSetPropertyAsync(bookIds, b => b.LocationId, newLocationId, ct);

    public Task BulkSetRatingAsync(IReadOnlyList<int> bookIds,
        int? newRatingId, CancellationToken ct = default)
        => BulkSetPropertyAsync(bookIds, b => b.RatingId, newRatingId, ct);

    public Task BulkSetFormatAsync(IReadOnlyList<int> bookIds,
        int? newFormatId, CancellationToken ct = default)
        => BulkSetPropertyAsync(bookIds, b => b.FormatId, newFormatId, ct);

    public Task BulkSetLanguageAsync(IReadOnlyList<int> bookIds,
        int? newLanguageId, CancellationToken ct = default)
        => BulkSetPropertyAsync(bookIds, b => b.LanguageId, newLanguageId, ct);

    public Task BulkSetOwnerAsync(IReadOnlyList<int> bookIds,
        int? newOwnerId, CancellationToken ct = default)
        => BulkSetPropertyAsync(bookIds, b => b.OwnerId, newOwnerId, ct);

    public Task BulkSetCollectionAsync(IReadOnlyList<int> bookIds,
        int collectionId, CancellationToken ct = default)
        => BulkSetPropertyAsync(bookIds, b => b.CollectionId, (int?)collectionId, ct);

    // ---------------------------------------------------------------------------
    // SavedSearch CRUD
    // ---------------------------------------------------------------------------

    public async Task<IReadOnlyList<SavedSearch>> GetSavedSearchesAsync(
        CancellationToken ct = default)
    {
        await using var dbContext = await _factory.CreateDbContextAsync(ct);
        return await dbContext.SavedSearches.OrderBy(s => s.Name).ToListAsync(ct);
    }

    public async Task AddSavedSearchAsync(SavedSearch search, CancellationToken ct = default)
    {
        search.CreatedAt = DateTime.UtcNow;
        await using var dbContext = await _factory.CreateDbContextAsync(ct);
        dbContext.SavedSearches.Add(search);
        await dbContext.SaveChangesAsync(ct);
    }

    public async Task UpdateSavedSearchAsync(SavedSearch search, CancellationToken ct = default)
    {
        await using var dbContext = await _factory.CreateDbContextAsync(ct);
        await dbContext.SavedSearches
            .Where(s => s.SavedSearchId == search.SavedSearchId)
            .ExecuteUpdateAsync(s => s
                .SetProperty(x => x.Name, TextNormalization.ToComposedForm(search.Name))
                .SetProperty(x => x.QueryJson, TextNormalization.ToComposedForm(search.QueryJson)), ct);
    }

    public async Task DeleteSavedSearchAsync(int savedSearchId, CancellationToken ct = default)
    {
        await using var dbContext = await _factory.CreateDbContextAsync(ct);
        await dbContext.SavedSearches
            .Where(s => s.SavedSearchId == savedSearchId)
            .ExecuteDeleteAsync(ct);
    }
}
