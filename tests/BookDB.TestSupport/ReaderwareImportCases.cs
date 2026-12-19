using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using BookDB.Data.DbContexts;
using BookDB.Logic.Import;
using BookDB.Logic.Lookups;
using BookDB.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace BookDB.TestSupport;

/// <summary>
/// The Readerware import's cases, which every engine's class inherits so none passes a weaker set. Loans: the
/// fixture's borrowers and loans come across with every field and date, onto a book matched by ISBN as onto a new one;
/// a loan whose book or borrower is missing is named; two copies out are both kept and said so; a second import adds
/// nothing; a cancelled one writes no loans; and a loan write that fails after the borrowers were saved is reported,
/// and the next import completes the loans without a second borrower. Volumes and chapters: only the real ones come
/// across, with their content and the library's people (the other file). Each test gets a library of its own.
/// </summary>
public abstract partial class ReaderwareImportCases : IAsyncLifetime
{
    private const string FirstLentIsbn = "9789176215197";

    private static readonly string FixtureFolder = System.IO.Path.Combine(AppContext.BaseDirectory, "TestData", "ReaderwareLoans");

    private ServiceProvider? _services;

    /// <summary>Why the engine cannot run here, or null when it can.</summary>
    protected virtual string? SkipReason => null;

    /// <summary>Whether the engine takes a name with and without its accents as one, as MySQL and MariaDB do.</summary>
    protected virtual bool TakesAccentsAsOne => false;

    /// <summary>A new, migrated, empty library on the engine, its provider registered.</summary>
    protected abstract Task<ServiceProvider> CreateLibraryAsync(CancellationToken cancellationToken);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private IDbContextFactory<BookDbContext> Factory => _services!.GetRequiredService<IDbContextFactory<BookDbContext>>();

    public async ValueTask InitializeAsync()
    {
        if (SkipReason is null)
            _services = await CreateLibraryAsync(Token);
    }

    public virtual async ValueTask DisposeAsync()
    {
        if (_services is not null)
            await _services.DisposeAsync();
    }

    private void SkipUnlessAvailable() => Assert.SkipWhen(SkipReason is not null, SkipReason ?? string.Empty);

    private sealed class Policy(string policy) : ISettingsService
    {
        public Task<string?> GetAsync(string key, CancellationToken ct = default) =>
            Task.FromResult<string?>(key == "Import.OverwritePolicy" ? policy : null);

        public Task SetAsync(string key, string? value, CancellationToken ct = default) => Task.CompletedTask;
    }

    private sealed class OneBackup(ParsedBackup backup) : IBackupParser
    {
        public Task<ParsedBackup> ParseAsync(string path, CancellationToken ct = default) => Task.FromResult(backup);
    }

    private async Task<int> CollectionIdAsync()
    {
        await using var db = await Factory.CreateDbContextAsync(Token);
        return await db.Collections.Select(collection => collection.CollectionId).FirstAsync(Token);
    }

    // Cancels the import when its first batch of books reports, before the loans.
    private sealed class CancelAfterFirstBatch(CancellationTokenSource source) : IProgress<ImportProgress>
    {
        public void Report(ImportProgress value) => source.Cancel();
    }

    private async Task<ImportResult> ImportAsync(
        IBackupParser parser, IDbContextFactory<BookDbContext>? factory = null, string policy = "FillMissing",
        string path = "backup", IProgress<ImportProgress>? progress = null, CancellationToken? cancellationToken = null)
    {
        var service = new ImportService(factory ?? Factory, parser, new Policy(policy), NullLogger<ImportService>.Instance);
        return await service.ImportAsync(path, await CollectionIdAsync(), progress, cancellationToken: cancellationToken ?? Token);
    }

    private Task<ImportResult> ImportFixtureAsync(IDbContextFactory<BookDbContext>? factory = null, string policy = "FillMissing",
        IProgress<ImportProgress>? progress = null, CancellationToken? cancellationToken = null) =>
        ImportAsync(new ReaderwareBackupParser(), factory, policy, FixtureFolder, progress, cancellationToken);

    private async Task<List<Loan>> LoansAsync()
    {
        await using var db = await Factory.CreateDbContextAsync(Token);
        return await db.Loans.Include(loan => loan.Book).Include(loan => loan.Borrower).OrderBy(loan => loan.LoanExternalId).ToListAsync(Token);
    }

    private async Task<int> BorrowerCountAsync()
    {
        await using var db = await Factory.CreateDbContextAsync(Token);
        return await db.Borrowers.CountAsync(Token);
    }

    private static DateTime Utc(int year, int month, int day) => new(year, month, day, 0, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task TheFixturesBorrowers_ComeAcrossWithEveryField()
    {
        SkipUnlessAvailable();

        var result = await ImportFixtureAsync();

        Assert.Empty(result.Messages);
        await using var db = await Factory.CreateDbContextAsync(Token);
        var borrowers = await db.Borrowers.OrderBy(borrower => borrower.BorrowerExternalId).ToListAsync(Token);
        Assert.Equal(2, borrowers.Count);
        var ylva = borrowers.Single(borrower => borrower.FirstName == "Ylva");
        Assert.Equal("Exempelsson", ylva.LastName);
        Assert.Equal("12", ylva.BorrowerExternalId);
        Assert.Equal(0, ylva.StatusId);
        Assert.Equal("ylva@example.com", ylva.Email);
        Assert.Equal("555-0101", ylva.Phone1);
        Assert.Equal("555-0102", ylva.Phone2);
        Assert.Equal("555-0103", ylva.Fax);
        Assert.Equal("Exempelklubben", ylva.Organization);
        Assert.Equal("Exempelgatan 1", ylva.Address1);
        Assert.Equal("Lägenhet 2", ylva.Address2);
        Assert.Equal("Exempelstad", ylva.City);
        Assert.Equal("Exempellän", ylva.State);
        Assert.Equal("123 45", ylva.PostalCode);
        Assert.Null(ylva.Country);
        Assert.Equal("Otto", borrowers.Single(borrower => borrower.BorrowerExternalId == "5").FirstName);
    }

    [Fact]
    public async Task TheFixturesLoans_ComeAcrossTiedToTheirBookAndBorrowerWithTheirDates()
    {
        SkipUnlessAvailable();

        await ImportFixtureAsync();

        var loans = await LoansAsync();
        Assert.Equal(3, loans.Count);

        var first = loans.Single(loan => loan.LoanExternalId == "2");
        Assert.Equal(FirstLentIsbn, first.Book!.Isbn);
        Assert.Equal("Ylva", first.Borrower!.FirstName);
        Assert.Equal(Utc(2026, 10, 8), first.LoanedDate);
        Assert.Equal(Utc(2026, 10, 15), first.DueDate);
        Assert.Null(first.ReturnedDate);

        var second = loans.Single(loan => loan.LoanExternalId == "1");
        Assert.Equal("Otto", second.Borrower!.FirstName);
        Assert.Null(second.ReturnedDate);

        var returned = loans.Single(loan => loan.LoanExternalId == "3");
        Assert.Equal(Utc(2026, 9, 1), returned.LoanedDate);
        Assert.Equal(Utc(2026, 9, 10), returned.ReturnedDate);
    }

    [Fact]
    public async Task ALoanOnABookMatchedByIsbn_AttachesToThatBook()
    {
        SkipUnlessAvailable();
        int bookId;
        await using (var db = await Factory.CreateDbContextAsync(Token))
        {
            var book = new Book { Title = "Already here", Isbn = FirstLentIsbn };
            db.Books.Add(book);
            await db.SaveChangesAsync(Token);
            bookId = book.BookId;
        }

        await ImportFixtureAsync();

        var loans = await LoansAsync();
        Assert.Equal(bookId, loans.Single(loan => loan.LoanExternalId == "2").BookId);
        await using var check = await Factory.CreateDbContextAsync(Token);
        Assert.Equal(1, await check.Books.CountAsync(book => book.Isbn == FirstLentIsbn, Token));
    }

    private static ParsedBook Book(int rowKey, string title) => new() { RowKey = rowKey, Title = title, Isbn = "978000000000" + rowKey };

    private static ParsedBorrower Borrower(int rowKey, string first, string? externalId = null, string? email = null) =>
        new(rowKey, first, "Provsson", externalId, null, null, null, null, null, null, null, null, email, null, 0);

    private static ParsedLoan Loan(int rowKey, int bookRowKey, int borrowerRowKey, DateTime? returned = null) =>
        new(rowKey, bookRowKey, borrowerRowKey, Utc(2026, 10, rowKey), null, returned, rowKey.ToString(System.Globalization.CultureInfo.InvariantCulture));

    [Fact]
    public async Task ALoanWhoseBookWasNotImported_IsNamedAndLeftOut()
    {
        SkipUnlessAvailable();
        var backup = new ParsedBackup
        {
            Books = [Book(1, "Present")],
            Borrowers = [Borrower(1, "Otto")],
            Loans = [Loan(1, 77, 1)],
        };

        var result = await ImportAsync(new OneBackup(backup));

        Assert.Equal(new ImportMessage(ImportMessageKind.LoanBookMissing, Book: "77", Value: "Otto Provsson"), Assert.Single(result.Messages));
        Assert.Empty(await LoansAsync());
    }

    [Fact]
    public async Task ALoanWhoseBorrowerIsNotInTheBackup_IsNamedAndLeftOut()
    {
        SkipUnlessAvailable();
        var backup = new ParsedBackup
        {
            Books = [Book(1, "Present")],
            Borrowers = [Borrower(1, "Otto")],
            Loans = [Loan(1, 1, 9)],
        };

        var result = await ImportAsync(new OneBackup(backup));

        Assert.Equal(new ImportMessage(ImportMessageKind.LoanBorrowerMissing, Book: "Present", Value: "9"), Assert.Single(result.Messages));
        Assert.Empty(await LoansAsync());
        Assert.Equal(1, await BorrowerCountAsync());
    }

    [Fact]
    public async Task TwoOpenLoansOnOneBook_BothComeAcross_WithAWarning()
    {
        SkipUnlessAvailable();
        var backup = new ParsedBackup
        {
            Books = [Book(1, "Two copies")],
            Borrowers = [Borrower(1, "Otto", "5"), Borrower(2, "Ylva", "12")],
            Loans = [Loan(1, 1, 1), Loan(2, 1, 2)],
        };

        var result = await ImportAsync(new OneBackup(backup));

        Assert.Equal(new ImportMessage(ImportMessageKind.MoreThanOneCopyOut, Book: "Two copies"), Assert.Single(result.Messages));
        Assert.Equal(2, (await LoansAsync()).Count(loan => loan.ReturnedDate is null));
    }

    [Fact]
    public async Task ABorrowerWithoutAnId_IsMatchedByNameAndEmail_AndOneWithADifferentEmailIsAnotherPerson()
    {
        SkipUnlessAvailable();
        var first = new ParsedBackup { Borrowers = [Borrower(1, "Otto", email: "otto@example.org")] };
        await ImportAsync(new OneBackup(first));

        await ImportAsync(new OneBackup(new ParsedBackup
        {
            Borrowers = [Borrower(1, "OTTO", email: "otto@example.org"), Borrower(2, "Otto", email: "other@example.org")],
        }));

        Assert.Equal(2, await BorrowerCountAsync());
    }

    [Fact]
    public async Task ASecondImport_AddsNothing()
    {
        SkipUnlessAvailable();
        await ImportFixtureAsync();

        var second = await ImportFixtureAsync();

        // The books keep the volumes the first pass gave them, which the import says; nothing else is reported.
        Assert.All(second.Messages, message => Assert.Equal(ImportMessageKind.VolumesKept, message.Kind));
        Assert.Equal(2, await BorrowerCountAsync());
        Assert.Equal(3, (await LoansAsync()).Count);
        Assert.Equal((0, 2, 0, 3),
            (second.BorrowersAdded, second.BorrowersAlreadyPresent, second.LoansAdded, second.LoansAlreadyPresent));
    }

    [Fact]
    public async Task ThePreview_CountsTheBackupsBorrowersAndLoans_AndWritesNothing()
    {
        SkipUnlessAvailable();
        var service = new ImportService(Factory, new ReaderwareBackupParser(), new Policy("Skip"), NullLogger<ImportService>.Instance);

        var preview = await service.PreviewAsync(FixtureFolder, await CollectionIdAsync(), Token);

        Assert.Equal(2, preview.BorrowerCount);
        Assert.Equal(3, preview.LoanCount);
        Assert.Equal(0, await BorrowerCountAsync());
        Assert.Empty(await LoansAsync());
    }

    [Fact]
    public async Task TheReport_CountsTheBorrowersAndLoansThatCameAcross()
    {
        SkipUnlessAvailable();

        var result = await ImportFixtureAsync();

        Assert.Equal((2, 0, 3, 0),
            (result.BorrowersAdded, result.BorrowersAlreadyPresent, result.LoansAdded, result.LoansAlreadyPresent));
    }

    [Fact]
    public async Task ALoanReturnedInTheApp_IsNotReopenedByAnotherImport()
    {
        SkipUnlessAvailable();
        await ImportFixtureAsync();
        await using (var db = await Factory.CreateDbContextAsync(Token))
        {
            var loan = await db.Loans.AsTracking().SingleAsync(l => l.LoanExternalId == "2", Token);
            loan.ReturnedDate = Utc(2026, 10, 12);
            await db.SaveChangesAsync(Token);
        }

        await ImportFixtureAsync();

        Assert.Equal(Utc(2026, 10, 12), (await LoansAsync()).Single(loan => loan.LoanExternalId == "2").ReturnedDate);
        Assert.Equal(3, (await LoansAsync()).Count);
    }

    [Fact]
    public async Task ACancelledImport_WritesNoLoansAndNoBorrowers()
    {
        SkipUnlessAvailable();
        await using (var db = await Factory.CreateDbContextAsync(Token))
        {
            db.Books.Add(new Book { Title = "Already here", Isbn = FirstLentIsbn });
            await db.SaveChangesAsync(Token);
        }

        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var result = await ImportFixtureAsync(
            progress: new CancelAfterFirstBatch(cancellation), cancellationToken: cancellation.Token);

        Assert.True(result.WasCancelled);
        Assert.Empty(await LoansAsync());
        Assert.Equal(0, await BorrowerCountAsync());
    }

    [Fact]
    public async Task ALoanWriteThatFails_IsReported_AndTheNextImportCompletesTheLoansWithoutASecondBorrower()
    {
        SkipUnlessAvailable();

        var failed = await ImportFixtureAsync(new Refuses<Loan>(Factory));

        Assert.Equal(ImportMessageKind.LoansFailed, Assert.Single(failed.Messages).Kind);
        Assert.Empty(await LoansAsync());
        Assert.Equal(2, await BorrowerCountAsync());

        var completed = await ImportFixtureAsync();

        Assert.All(completed.Messages, message => Assert.Equal(ImportMessageKind.VolumesKept, message.Kind));
        Assert.Equal(3, (await LoansAsync()).Count);
        Assert.Equal(2, await BorrowerCountAsync());
    }

    [Fact]
    public async Task ABorrowerWrittenDecomposed_IsTheSameBorrowerOnASecondImport_ByNameAndById()
    {
        SkipUnlessAvailable();
        var backup = new ParsedBackup
        {
            Books = [Book(1, "Lent")],
            Borrowers = [Borrower(1, "A\u030asa", email: "a\u030asa@example.org"), Borrower(2, "Otto", externalId: "o\u0308-7")],
            Loans = [Loan(1, 1, 1), Loan(2, 1, 2, returned: Utc(2026, 10, 20))],
        };
        await ImportAsync(new OneBackup(backup));

        var second = await ImportAsync(new OneBackup(backup));

        Assert.Equal((0, 2, 0, 2),
            (second.BorrowersAdded, second.BorrowersAlreadyPresent, second.LoansAdded, second.LoansAlreadyPresent));
    }

    [Fact]
    public async Task ThePreview_CountsTheBorrowersAndLoansTheImportThenAdds()
    {
        SkipUnlessAvailable();
        var earlier = new ParsedBackup { Books = [Book(1, "Lent")], Borrowers = [Borrower(1, "Otto", "5")], Loans = [Loan(1, 1, 1)] };
        var later = new ParsedBackup
        {
            Books = [Book(1, "Lent"), Book(2, "New and lent")],
            Borrowers = [Borrower(1, "Otto", "5"), Borrower(2, "Ylva", "12")],
            Loans = [Loan(1, 1, 1), Loan(2, 2, 1), Loan(3, 1, 2), Loan(4, 77, 1), Loan(5, 1, 99)],
        };
        await ImportAsync(new OneBackup(earlier));

        foreach (var expected in new[] { (1, 2), (0, 0) })
        {
            var (preview, result) = await PreviewAndImportAsync(later);

            Assert.Equal(expected, (preview.BorrowerCount, preview.LoanCount));
            Assert.Equal(expected, (result.BorrowersAdded, result.LoansAdded));
        }
    }

    [Fact]
    public async Task LoansThatCannotBeSaved_AreNotSaidToBeOut()
    {
        SkipUnlessAvailable();
        var backup = new ParsedBackup
        {
            Books = [Book(1, "Two copies")],
            Borrowers = [Borrower(1, "Otto", "5"), Borrower(2, "Ylva", "12")],
            Loans = [Loan(1, 1, 1), Loan(2, 1, 2)],
        };

        var result = await ImportAsync(new OneBackup(backup), new Refuses<Loan>(Factory));

        Assert.Equal(ImportMessageKind.LoansFailed, Assert.Single(result.Messages).Kind);
    }
}
