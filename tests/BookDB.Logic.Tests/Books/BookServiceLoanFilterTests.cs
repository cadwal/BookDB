using BookDB.Data.Sqlite;
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using BookDB.Data.DbContexts;
using BookDB.Logic.Books;
using BookDB.Models.Entities;
using DbUp;
using Microsoft.EntityFrameworkCore;
using Xunit;
using BookDB.TestSupport;

namespace BookDB.Logic.Tests.Books;

/// <summary>
/// Integration tests for the BookService.GetBooksAsync loaned-out filter.
/// Uses temp-file SQLite + DbUp pattern. Loans are inserted directly via DbContext
/// (not via LoanService) to avoid dependency ordering.
/// </summary>
public sealed class BookServiceLoanFilterTests : IDisposable
{
    private readonly string _dbPath;
    private readonly TestBookDbContextFactory _factory;
    private readonly BookService _sut;

    public BookServiceLoanFilterTests()
    {
        _dbPath = Path.Combine(TestTemp.Root, $"bookdb_loanfilter_test_{Guid.NewGuid():N}.db");
        var connectionString = $"Data Source={_dbPath}";

        var upgrader = SqliteExtensions.SqliteDatabase(DeployChanges.To, connectionString)
            .WithScriptsEmbeddedInAssembly(
                Assembly.GetAssembly(typeof(BookDB.Data.Sqlite.SqliteDbUpRunner))!,
                name => name.Contains(".Migrations."))
            .LogToNowhere()
            .Build();
        var result = upgrader.PerformUpgrade();
        if (!result.Successful)
            throw new InvalidOperationException($"DbUp migration failed: {result.Error}");

        var options = new DbContextOptionsBuilder<BookDbContext>()
            .UseBookDbSqlite(connectionString)
            .UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking)
            .Options;
        _factory = new TestBookDbContextFactory(options);
        _sut = new BookService(_factory);
    }

    public void Dispose()
    {
        SqliteTestDatabase.Delete(_dbPath);
    }

    [Fact]
    public async Task GetBooksAsync_WithIsLoanedOutFilter_ReturnsOnlyLoanedBooks()
    {
        var ct = TestContext.Current.CancellationToken;

        // Seed a borrower (required for Loan FK)
        await using var db = await _factory.CreateDbContextAsync(ct);
        var borrower = new Borrower { FirstName = "Alice", LastName = "Test" };
        db.Borrowers.Add(borrower);
        var book1 = new Book { Title = "Loaned Book" };
        var book2 = new Book { Title = "Not Loaned Book" };
        db.Books.Add(book1);
        db.Books.Add(book2);
        await db.SaveChangesAsync(ct);

        // Create an active loan for book1 only
        var loan = new Loan
        {
            BookId = book1.BookId,
            BorrowerId = borrower.BorrowerId,
            LoanedDate = DateTime.UtcNow,
            ReturnedDate = null
        };
        db.Loans.Add(loan);
        await db.SaveChangesAsync(ct);

        // Act: filter by isLoanedOut = true
        var (books, filteredTotal, _) = await _sut.GetBooksAsync(
            collectionIds: null,
            searchBookIds: null,
            facetFilters: null,
            sortColumn: null,
            sortAscending: true,
            skip: 0,
            take: 100,
            isLoanedOut: true,
            ct: ct);

        // Assert: only book1 returned
        Assert.Equal(1, filteredTotal);
        Assert.Single(books);
        Assert.Equal(book1.BookId, books[0].BookId);
        Assert.True(books[0].IsLoaned);
        Assert.Equal("Alice Test", books[0].LoanedToName);
    }

    [Theory]
    [InlineData(true, new[] { "Not Loaned A", "Not Loaned B", "Lent To Anna", "Lent To Bertil" })]
    [InlineData(false, new[] { "Lent To Bertil", "Lent To Anna", "Not Loaned A", "Not Loaned B" })]
    public async Task GetBooksAsync_SortedByLoanedTo_OrdersByTheCurrentBorrowersName(bool ascending, string[] expectedTitles)
    {
        var ct = TestContext.Current.CancellationToken;

        await using var db = await _factory.CreateDbContextAsync(ct);
        var anna = new Borrower { FirstName = "Anna", LastName = "Andersson" };
        var bertil = new Borrower { FirstName = "Bertil", LastName = "Berg" };
        db.Borrowers.AddRange(anna, bertil);
        var toBertil = new Book { Title = "Lent To Bertil" };
        var toAnna = new Book { Title = "Lent To Anna" };
        var returned = new Book { Title = "Not Loaned B" };
        db.Books.AddRange(toBertil, toAnna, returned, new Book { Title = "Not Loaned A" });
        await db.SaveChangesAsync(ct);
        db.Loans.AddRange(
            new Loan { BookId = toBertil.BookId, BorrowerId = bertil.BorrowerId, LoanedDate = DateTime.UtcNow },
            new Loan { BookId = toAnna.BookId, BorrowerId = anna.BorrowerId, LoanedDate = DateTime.UtcNow },
            // A returned loan names nobody: an earlier borrower must not place the book.
            new Loan { BookId = returned.BookId, BorrowerId = anna.BorrowerId, LoanedDate = DateTime.UtcNow.AddDays(-7), ReturnedDate = DateTime.UtcNow.AddDays(-1) });
        await db.SaveChangesAsync(ct);

        var (books, _, _) = await _sut.GetBooksAsync(
            collectionIds: null,
            searchBookIds: null,
            facetFilters: null,
            sortColumn: "LoanedToName",
            sortAscending: ascending,
            skip: 0,
            take: 100,
            ct: ct);

        Assert.Equal(expectedTitles, books.Select(b => b.Title));
    }

    [Fact]
    public async Task GetBooksAsync_ABookWithTwoCopiesOut_IsListedOnce_UnderItsEarliestOpenLoan()
    {
        var ct = TestContext.Current.CancellationToken;

        await using var db = await _factory.CreateDbContextAsync(ct);
        var anna = new Borrower { FirstName = "Anna", LastName = "Andersson" };
        var bertil = new Borrower { FirstName = "Bertil", LastName = "Berg" };
        db.Borrowers.AddRange(anna, bertil);
        var twoCopies = new Book { Title = "Two copies" };
        var toAnna = new Book { Title = "Lent To Anna" };
        db.Books.AddRange(twoCopies, toAnna);
        await db.SaveChangesAsync(ct);
        // A Readerware backup can lend two copies of one book; both come across open. The earlier loan is Bertil's,
        // so the book sorts after Anna's though Anna's name is the lesser.
        db.Loans.Add(new Loan { BookId = twoCopies.BookId, BorrowerId = bertil.BorrowerId, LoanedDate = DateTime.UtcNow });
        await db.SaveChangesAsync(ct);
        db.Loans.AddRange(
            new Loan { BookId = twoCopies.BookId, BorrowerId = anna.BorrowerId, LoanedDate = DateTime.UtcNow },
            new Loan { BookId = toAnna.BookId, BorrowerId = anna.BorrowerId, LoanedDate = DateTime.UtcNow });
        await db.SaveChangesAsync(ct);

        var (books, filteredTotal, _) = await _sut.GetBooksAsync(
            collectionIds: null,
            searchBookIds: null,
            facetFilters: null,
            sortColumn: "LoanedToName",
            sortAscending: true,
            skip: 0,
            take: 100,
            isLoanedOut: true,
            ct: ct);

        Assert.Equal(2, filteredTotal);
        Assert.Equal(["Lent To Anna", "Two copies"], books.Select(b => b.Title));
        Assert.Equal("Bertil Berg", books[1].LoanedToName);
    }

    [Fact]
    public async Task GetBooksAsync_WithIsLoanedOutFilter_ExcludesReturnedBooks()
    {
        var ct = TestContext.Current.CancellationToken;

        // Seed a borrower and a book with a returned loan
        await using var db = await _factory.CreateDbContextAsync(ct);
        var borrower = new Borrower { FirstName = "Bob", LastName = "Test" };
        db.Borrowers.Add(borrower);
        var book = new Book { Title = "Returned Book" };
        db.Books.Add(book);
        await db.SaveChangesAsync(ct);

        // Create a returned loan (ReturnedDate is set)
        var loan = new Loan
        {
            BookId = book.BookId,
            BorrowerId = borrower.BorrowerId,
            LoanedDate = DateTime.UtcNow.AddDays(-7),
            ReturnedDate = DateTime.UtcNow.AddDays(-1)
        };
        db.Loans.Add(loan);
        await db.SaveChangesAsync(ct);

        // Act: filter by isLoanedOut = true
        var (books, filteredTotal, _) = await _sut.GetBooksAsync(
            collectionIds: null,
            searchBookIds: null,
            facetFilters: null,
            sortColumn: null,
            sortAscending: true,
            skip: 0,
            take: 100,
            isLoanedOut: true,
            ct: ct);

        // Assert: zero books returned (loan was returned)
        Assert.Equal(0, filteredTotal);
        Assert.Empty(books);
    }

    [Fact]
    public async Task GetFilteredBookIdentitiesAsync_ReturnsEveryBookPastTheLargestPage()
    {
        var ct = TestContext.Current.CancellationToken;
        await using (var db = await _factory.CreateDbContextAsync(ct))
        {
            for (var i = 1; i <= 1100; i++)
                db.Books.Add(new Book { Title = $"Book {i:D4}", Isbn = i == 1 ? "9780441013593" : null });
            await db.SaveChangesAsync(ct);
        }

        var identities = await _sut.GetFilteredBookIdentitiesAsync(null, null, null, ct: ct);

        Assert.Equal(1100, identities.Count);
        Assert.Equal(("Book 0001", "9780441013593"), (identities[0].Title, identities[0].Isbn));
    }

    [Fact]
    public async Task GetFilteredBookIdentitiesAsync_AppliesTheSearchAndTheLoanedOutFilter()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = await _factory.CreateDbContextAsync(ct);
        var borrower = new Borrower { FirstName = "Alice", LastName = "Test" };
        var lentAndFound = new Book { Title = "Lent and found" };
        var lentNotFound = new Book { Title = "Lent not found" };
        var foundNotLent = new Book { Title = "Found not lent" };
        db.Borrowers.Add(borrower);
        db.Books.AddRange(lentAndFound, lentNotFound, foundNotLent);
        await db.SaveChangesAsync(ct);
        db.Loans.AddRange(
            new Loan { BookId = lentAndFound.BookId, BorrowerId = borrower.BorrowerId, LoanedDate = DateTime.UtcNow },
            new Loan { BookId = lentNotFound.BookId, BorrowerId = borrower.BorrowerId, LoanedDate = DateTime.UtcNow });
        await db.SaveChangesAsync(ct);
        var searchIds = new[] { lentAndFound.BookId, foundNotLent.BookId };

        var searched = await _sut.GetFilteredBookIdentitiesAsync(null, searchIds, null, ct: ct);
        var searchedAndLent = await _sut.GetFilteredBookIdentitiesAsync(null, searchIds, null, isLoanedOut: true, ct: ct);
        var matchedNothing = await _sut.GetFilteredBookIdentitiesAsync(null, [], null, ct: ct);

        Assert.Equal(new[] { foundNotLent.BookId, lentAndFound.BookId }, searched.Select(b => b.BookId));
        Assert.Equal(new[] { lentAndFound.BookId }, searchedAndLent.Select(b => b.BookId));
        Assert.Empty(matchedNothing);
    }
}
