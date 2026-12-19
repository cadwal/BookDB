using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using BookDB.Data;
using BookDB.Data.DbContexts;
using BookDB.Logic.Books;
using BookDB.Logic.Cataloguing;
using BookDB.Logic.Lookups;
using BookDB.Models.Entities;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;

namespace BookDB.Logic.Import;

/// <summary>
/// Orchestrates dry-run preview and full import of Readerware backup data.
/// Each book is written in a transaction of its own, so it comes across whole or not at all; the library's names are
/// read again, and progress is reported, for every <see cref="BatchSize"/> books.
/// </summary>
public sealed class ImportService : IImportService
{
    private readonly IDbContextFactory<BookDbContext> _factory;
    private readonly IBackupParser _parser;
    private readonly ISettingsService _settingsService;
    private readonly ILogger<ImportService> _logger;
    private readonly IDefaultCurrencyService? _defaultCurrency;
    private const int BatchSize = 10;

    /// <summary>
    /// <paramref name="defaultCurrency"/>, the library's default, answers the currency symbol it uses; without it, only
    /// a symbol written as a code is answered before the user is asked.
    /// </summary>
    public ImportService(
        IDbContextFactory<BookDbContext> factory,
        IBackupParser parser,
        ISettingsService settingsService,
        ILogger<ImportService> logger,
        IDefaultCurrencyService? defaultCurrency = null)
    {
        _factory = factory;
        _parser = parser;
        _settingsService = settingsService;
        _logger = logger;
        _defaultCurrency = defaultCurrency;
    }

    private async Task<string?> DefaultCurrencyAsync(CancellationToken ct)
        => _defaultCurrency is null ? null : await _defaultCurrency.GetAsync(ct);

    /// <summary>
    /// Dry-run preview: parse the backup and check for duplicates but write nothing to DB.
    /// </summary>
    public async Task<ImportPreview> PreviewAsync(
        string path,
        int collectionId,
        CancellationToken ct = default)
    {
        var parsed = await _parser.ParseAsync(path, ct);
        var defaultCurrency = await DefaultCurrencyAsync(ct);
        var currencies = ImportCurrencies.Rows(parsed.Books, defaultCurrency);
        ImportCurrencies.Apply(parsed.Books, ImportCurrencies.Answers(currencies));

        var recordsWithIsbn = parsed.Books.Count(b => !string.IsNullOrWhiteSpace(b.Isbn));

        await using var dbContext = await _factory.CreateDbContextAsync(ct);

        var matches = await LibraryBookMatcher.MatchAsync(dbContext, parsed.Books, ct);
        var matched = matches.BookIds;
        var states = await LibraryBookState.LoadAsync(dbContext, matched.Values.Distinct().ToList(), ct);
        var (newBorrowerCount, newLoans) = await PlanLoansAsync(dbContext, parsed, matched, ct);
        var fills = await PlanFillsAsync(dbContext, parsed, matched, states, newLoans, collectionId, ct);

        var sampleRows = new List<ImportSampleRow>();
        for (int i = 0; i < Math.Min(10, parsed.Books.Count); i++)
        {
            var book = parsed.Books[i];
            sampleRows.Add(new ImportSampleRow(
                RowNumber: i + 1,
                Title: book.Title,
                Isbn: book.Isbn,
                AuthorDisplay: GetFirstContributorDisplay(book),
                PublisherName: null, // Not resolving publisher names in preview (perf)
                HasCover: parsed.FullImagesByRowKey.ContainsKey(book.RowKey) || parsed.ThumbImagesByRowKey.ContainsKey(book.RowKey),
                DuplicateNote: null));
        }

        var newBooks = parsed.Books
            .Where(book => !matched.ContainsKey(book.RowKey) && !matches.RepeatedIsbns.Contains(book.RowKey))
            .ToList();

        return new ImportPreview(
            TotalRecords: parsed.Books.Count,
            RecordsWithIsbn: recordsWithIsbn,
            RecordsWithoutIsbn: parsed.Books.Count - recordsWithIsbn,
            RecordsWithCovers: parsed.FullImagesByRowKey.Keys.Union(parsed.ThumbImagesByRowKey.Keys).Count(),
            BorrowerCount: newBorrowerCount,
            LoanCount: newLoans.Count,
            Warnings:
            [
                .. parsed.Warnings, .. parsed.Books.Where(book => matches.RepeatedIsbns.Contains(book.RowKey)).Select(IsbnRepeated),
                .. await LibraryNameTwins.FindAsync(dbContext, newBooks, fills, ct),
            ],
            SampleRows: sampleRows,
            MatchedBookCount: matched.Count,
            Fills: fills,
            NewBooks: newBooks.Select(BookRow).ToList(),
            Currencies: currencies,
            NewBookCurrencies: ImportCurrencies.Rows(newBooks, defaultCurrency),
            MatchedBooks: parsed.Books.Where(book => matched.ContainsKey(book.RowKey))
                .Select(BookRow).ToList());
    }

    private static ImportBookRow BookRow(ParsedBook book) => new(book.Title, book.Isbn, GetFirstContributorDisplay(book));

    private static ImportMessage IsbnRepeated(ParsedBook book) =>
        new(ImportMessageKind.IsbnRepeated, Book: BookFill.BookName(book), Value: book.Isbn);

    private static async Task<string> CollectionNameAsync(BookDbContext db, int collectionId, CancellationToken ct) =>
        await db.Collections.Where(collection => collection.CollectionId == collectionId)
            .Select(collection => collection.Name).FirstOrDefaultAsync(ct) ?? string.Empty;

    /// <summary>
    /// What filling in what is missing will write to the books already in the library, read from the library and the
    /// backup alone; nothing is written.
    /// </summary>
    private static async Task<List<ImportFill>> PlanFillsAsync(
        BookDbContext db, ParsedBackup parsed, IReadOnlyDictionary<int, int> matched, Dictionary<int, LibraryBookState> states,
        IReadOnlyList<ParsedLoan> newLoans, int collectionId, CancellationToken ct)
    {
        var fills = new List<ImportFill>();
        if (matched.Count == 0) return fills;

        var collectionName = await CollectionNameAsync(db, collectionId, ct);
        var roles = await LoadRolesAsync(db, ct);

        // Two backup books may be one library book: what the first fills, the second finds filled.
        var planned = new HashSet<(int BookId, ImportFillField Field)>();
        foreach (var book in parsed.Books)
        {
            if (!matched.TryGetValue(book.RowKey, out var bookId) || !states.TryGetValue(bookId, out var state)) continue;
            var name = BookFill.BookName(book);
            var bookFills = BookFill.PlanFields(state.Book, book, collectionName)
                .Select(fill => new ImportFill(book.RowKey, name, fill.Field, fill.Value))
                .Concat(PlanLists(state, book, roles, BookPictures.Of(
                parsed.FullImagesByRowKey.GetValueOrDefault(book.RowKey), parsed.ThumbImagesByRowKey.GetValueOrDefault(book.RowKey))));
            fills.AddRange(bookFills.Where(fill => planned.Add((bookId, fill.Field))));
        }

        var chaptersByVolume = parsed.Chapters.ToLookup(chapter => chapter.VolumeRowKey);
        foreach (var group in RealVolumesByBook(parsed, chaptersByVolume))
        {
            if (!matched.TryGetValue(group.Key, out var bookId) || !states.TryGetValue(bookId, out var state) || state.HasVolumes)
                continue;
            if (!planned.Add((bookId, ImportFillField.Volumes))) continue;
            fills.Add(VolumesFill(group.Key, parsed, group.ToList(), chaptersByVolume));
        }

        var loansByBook = new Dictionary<int, List<ImportFillLoan>>();
        foreach (var loan in newLoans.Where(loan => matched.ContainsKey(loan.BookRowKey)))
            AddLoanFill(loansByBook, loan, parsed);
        fills.AddRange(LoanFills(loansByBook, parsed));

        return BookFill.InBackupOrder(fills, parsed.Books);
    }

    /// <summary>The borrowers and loans the import will add: those not in the library, a loan's book and borrower both in the backup.</summary>
    private static async Task<(int BorrowerCount, List<ParsedLoan> Loans)> PlanLoansAsync(
        BookDbContext db, ParsedBackup parsed, IReadOnlyDictionary<int, int> matched, CancellationToken ct)
    {
        var borrowerIds = MatchBorrowers(await db.Borrowers.AsNoTracking().ToListAsync(ct), parsed.Borrowers);
        var present = (await db.Loans.Select(loan => new { loan.BookId, loan.BorrowerId, loan.LoanedDate }).ToListAsync(ct))
            .Select(loan => (loan.BookId, loan.BorrowerId, loan.LoanedDate)).ToHashSet();
        var books = parsed.Books.Select(book => book.RowKey).ToHashSet();
        var borrowers = parsed.Borrowers.Select(borrower => borrower.RowKey).ToHashSet();
        var loans = parsed.Loans
            .Where(loan => books.Contains(loan.BookRowKey) && borrowers.Contains(loan.BorrowerRowKey))
            .Where(loan => !(matched.TryGetValue(loan.BookRowKey, out var bookId)
                && borrowerIds.TryGetValue(loan.BorrowerRowKey, out var borrowerId)
                && present.Contains((bookId, borrowerId, loan.LoanedDate))))
            .ToList();
        return (parsed.Borrowers.Count - borrowerIds.Count, loans);
    }

    /// <summary>
    /// The related lists a book already in the library has none of and the backup has: its people, categories, covers
    /// and thumbnails.
    /// </summary>
    private static IEnumerable<ImportFill> PlanLists(
        LibraryBookState state, ParsedBook parsed, ContributorRoleLookup roles, BookPictures pictures)
    {
        var name = BookFill.BookName(parsed);
        if (!state.HasContributors)
        {
            var people = CleanContributors(roles, parsed.ResolvedContributors.Select(contributor => (contributor.Role, contributor.DisplayName)))
                .Select(person => person.DisplayName).ToList();
            if (people.Count > 0)
                yield return new ImportFill(parsed.RowKey, name, ImportFillField.Contributors, people);
        }
        if (!state.HasCategories && parsed.ResolvedCategoryNames.Count > 0)
            yield return new ImportFill(parsed.RowKey, name, ImportFillField.Categories,
                parsed.ResolvedCategoryNames.Distinct(TextNormalization.IgnoreCaseAndComposition).ToList());
        if (!state.HasCover && pictures.Covers.Count > 0)
            yield return new ImportFill(parsed.RowKey, name, ImportFillField.CoverImages, pictures.Covers.Count);
        if (!state.HasThumbnail && pictures.Thumbnails.Count > 0)
            yield return new ImportFill(parsed.RowKey, name, ImportFillField.Thumbnails, pictures.Thumbnails.Count);
    }

    private static string BookName(ParsedBackup parsed, int rowKey) =>
        parsed.Books.FirstOrDefault(book => book.RowKey == rowKey) is { } book
            ? BookFill.BookName(book)
            : rowKey.ToString(CultureInfo.InvariantCulture);

    private static ImportFill VolumesFill(
        int bookRowKey, ParsedBackup parsed, IReadOnlyCollection<ParsedVolume> volumes, ILookup<int, ParsedChapter> chaptersByVolume) =>
        new(bookRowKey, BookName(parsed, bookRowKey), ImportFillField.Volumes,
            new ImportFillContents(volumes.Count, volumes.Sum(volume => chaptersByVolume[volume.VolumeRowKey].Count())));

    private static void AddLoanFill(Dictionary<int, List<ImportFillLoan>> loans, ParsedLoan loan, ParsedBackup parsed)
    {
        if (!loans.TryGetValue(loan.BookRowKey, out var list))
            loans[loan.BookRowKey] = list = [];
        var borrower = parsed.Borrowers.FirstOrDefault(candidate => candidate.RowKey == loan.BorrowerRowKey);
        list.Add(new ImportFillLoan(
            borrower is null ? loan.BorrowerRowKey.ToString(CultureInfo.InvariantCulture) : DisplayName(borrower), loan.LoanedDate));
    }

    private static IEnumerable<ImportFill> LoanFills(Dictionary<int, List<ImportFillLoan>> loans, ParsedBackup parsed) =>
        loans.Select(pair => new ImportFill(pair.Key, BookName(parsed, pair.Key), ImportFillField.Loans, pair.Value));

    /// <summary>The backup's real volumes (a title, or a chapter with content: not Readerware's empty default),
    /// by the row key of their book.</summary>
    private static List<IGrouping<int, ParsedVolume>> RealVolumesByBook(ParsedBackup parsed, ILookup<int, ParsedChapter> chaptersByVolume) =>
        parsed.Volumes
            .Where(volume => volume.IsReal(chaptersByVolume[volume.VolumeRowKey].Any(chapter => chapter.IsReal)))
            .GroupBy(volume => volume.BookRowKey)
            .ToList();

    private static string? GetFirstContributorDisplay(ParsedBook book)
    {
        var author = book.ResolvedContributors.FirstOrDefault(c => c.Role == "Author");
        if (string.IsNullOrWhiteSpace(author.DisplayName))
            return author.DisplayName;

        // Preview the same cleaned first author the import will create — unwrap a serialized "[A, B, C]" list and
        // strip any "(role)" suffix via the shared helper, so the preview never shows the raw bracketed blob.
        var first = PersonNameHelper.SplitSquished(author.DisplayName).FirstOrDefault();
        return first is null ? author.DisplayName : PersonNameHelper.ParseDisplayNameAndRoleHint(first).DisplayName;
    }

    /// <summary>
    /// Full import: parse backup, write all records to DB in batches.
    /// Reports progress via IProgress. Respects CancellationToken between batches.
    /// A book already in the library is treated as the saved <see cref="ImportPolicy"/> says. Each price takes the
    /// currency <paramref name="currencyBySymbol"/> gives its book's symbol (the preview's rows, answered); without
    /// the map, the symbols the preview resolves alone; a symbol with no answer leaves its prices without a currency.
    /// </summary>
    public async Task<ImportResult> ImportAsync(
        string path,
        int collectionId,
        IProgress<ImportProgress>? progress = null,
        IReadOnlyDictionary<string, string>? currencyBySymbol = null,
        CancellationToken cancellationToken = default)
    {
        var ct = cancellationToken;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        _logger.LogWarning("Import started — File: {FilePath}", path);

        var counters = new ImportCounters();
        var messages = new List<ImportMessage>();
        var wasCancelled = false;

        // Setup phase (settings, parse, ISBN pre-load) runs before the batch loop. If the import
        // is cancelled here — before any book is written — return a cancelled, empty result rather
        // than letting the OperationCanceledException escape. This mirrors the per-batch
        // cancellation handling below, so ImportAsync never throws on cancellation.
        ParsedBackup parsed;
        ImportRun run;
        try
        {
            var policy = ImportPolicies.Parse(await _settingsService.GetAsync(ImportPolicies.SettingKey, ct));
            parsed = await _parser.ParseAsync(path, ct);
            ImportCurrencies.Apply(parsed.Books, currencyBySymbol
                ?? ImportCurrencies.Answers(ImportCurrencies.Rows(parsed.Books, await DefaultCurrencyAsync(ct))));

            // The books already in the library, matched and read as they stand before anything is written
            await using var dbContext = await _factory.CreateDbContextAsync(ct);
            var matches = await LibraryBookMatcher.MatchAsync(dbContext, parsed.Books, ct);
            run = new ImportRun(
                policy, collectionId, await CollectionNameAsync(dbContext, collectionId, ct), matches,
                await LibraryBookState.LoadAsync(dbContext, matches.BookIds.Values.Distinct().ToList(), ct),
                await LoadRolesAsync(dbContext, ct));
        }
        catch (OperationCanceledException)
        {
            sw.Stop();
            _logger.LogWarning("Import cancelled during setup — File: {FilePath}", path);
            wasCancelled = true;
            WeakReferenceMessenger.Default.Send(new ImportCompleteMessage(0, 0, wasCancelled));
            return new ImportResult(0, 0, 0, 0, wasCancelled, messages);
        }

        var books = parsed.Books;
        var fullImages = parsed.FullImagesByRowKey;
        var thumbImages = parsed.ThumbImagesByRowKey;

        var batches = books
            .Select((book, index) => (book, index))
            .GroupBy(x => x.index / BatchSize)
            .Select(g => g.Select(x => x.book).ToList())
            .ToList();

        for (int batchIdx = 0; batchIdx < batches.Count; batchIdx++)
        {
            var batch = batches[batchIdx];

            try
            {
                ct.ThrowIfCancellationRequested();
                await ProcessBatchAsync(batch, run, fullImages, thumbImages, counters, messages, ct);
            }
            catch (OperationCanceledException)
            {
                wasCancelled = true;
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Batch {BatchIndex} failed during import of {FilePath}", batchIdx + 1, path);
                messages.Add(new ImportMessage(
                    ImportMessageKind.BatchFailed, Value: (batchIdx + 1).ToString(CultureInfo.InvariantCulture)));
            }

            var processed = Math.Min((batchIdx + 1) * BatchSize, books.Count);
            progress?.Report(new ImportProgress(processed, books.Count, batch[^1].Title));

            // Send progress message for wizard step 4
            WeakReferenceMessenger.Default.Send(new ImportProgressMessage(
                processed, books.Count, batch[^1].Title));
        }

        // Must run after all book batches complete so RowKey->BookId map is fully populated

        if (!wasCancelled && (parsed.Volumes.Count > 0 || parsed.Chapters.Count > 0))
        {
            try
            {
                await ImportVolumesAndChaptersAsync(parsed, run, messages, ct);
            }
            catch (OperationCanceledException)
            {
                wasCancelled = true;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Volume and chapter import failed for {FilePath}", path);
                messages.Add(new ImportMessage(ImportMessageKind.VolumesAndChaptersFailed));
            }
        }

        if (!wasCancelled && (parsed.Borrowers.Count > 0 || parsed.Loans.Count > 0))
        {
            try
            {
                await ImportBorrowersAndLoansAsync(parsed, run, counters, messages, ct);
            }
            catch (OperationCanceledException)
            {
                wasCancelled = true;
            }
        }

        sw.Stop();
        _logger.LogWarning(
            "Import completed — Imported: {ImportedCount}, Skipped: {SkippedCount}, Errors: {ErrorCount}, Notes: {NoteCount}, Duration: {DurationMs}ms",
            counters.Imported, counters.Skipped, messages.Count(message => message.IsFailure),
            messages.Count(message => !message.IsFailure), sw.ElapsedMilliseconds);

        var result = new ImportResult(
            counters.Imported, counters.Updated, counters.Skipped, counters.FlaggedNoIsbn, wasCancelled, messages,
            counters.BorrowersAdded, counters.BorrowersAlreadyPresent, counters.LoansAdded, counters.LoansAlreadyPresent,
            BookFill.InBackupOrder(run.Fills, parsed.Books));

        // Notify book list to refresh
        WeakReferenceMessenger.Default.Send(new ImportCompleteMessage(counters.Imported, counters.Updated, wasCancelled));

        return result;
    }

    /// <summary>
    /// What one import knows from its setup, and what it gathers along the way. The books already in the library are
    /// matched and read before anything is written, as the preview reads them.
    /// </summary>
    private sealed class ImportRun(
        ImportPolicy policy, int collectionId, string collectionName, LibraryMatches matches,
        Dictionary<int, LibraryBookState> states, ContributorRoleLookup roles)
    {
        public ImportPolicy Policy { get; } = policy;
        public int CollectionId { get; } = collectionId;
        public string CollectionName { get; } = collectionName;

        public LibraryMatches Matches { get; } = matches;

        /// <summary>Each matched library book as it stood, by its id; updated as lists are filled.</summary>
        public Dictionary<int, LibraryBookState> States { get; } = states;

        public ContributorRoleLookup Roles { get; } = roles;

        /// <summary>
        /// RowKey -> BookId for every book the import resolves, inserted or matched to one already in the library, for
        /// the volumes and chapters and the loans.
        /// </summary>
        public Dictionary<int, int> ResolvedBookIds { get; } = [];

        /// <summary>ISBN -> BookId of each book this import added, so a later row with the same ISBN is that book.</summary>
        public Dictionary<string, int> AddedIsbns { get; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>What was filled in the books already in the library.</summary>
        public List<ImportFill> Fills { get; } = [];
    }

    private sealed class ImportCounters
    {
        public int Imported;
        public int Updated;
        public int Skipped;
        public int FlaggedNoIsbn;
        public int BorrowersAdded;
        public int BorrowersAlreadyPresent;
        public int LoansAdded;
        public int LoansAlreadyPresent;
    }

    private async Task ProcessBatchAsync(
        List<ParsedBook> batch,
        ImportRun run,
        Dictionary<int, List<(int ImageIndex, byte[] Data)>> fullImages,
        Dictionary<int, List<(int ImageIndex, byte[] Data)>> thumbImages,
        ImportCounters counters,
        List<ImportMessage> messages,
        CancellationToken ct)
    {
        var caches = new ImportLookupCaches();
        await using (var dbContext = await _factory.CreateDbContextAsync(ct))
            await PreloadCachesAsync(dbContext, caches, ct);

        foreach (var parsedBook in batch)
        {
            ct.ThrowIfCancellationRequested();

            // Take the book's images out of the shared dictionaries up front so the memory is
            // reclaimable as soon as this iteration ends — the dictionaries otherwise hold the
            // whole catalog's covers until the last batch. No later pass reads them again.
            fullImages.Remove(parsedBook.RowKey, out var fullImageList);
            thumbImages.Remove(parsedBook.RowKey, out var thumbImageList);

            if (string.IsNullOrWhiteSpace(parsedBook.Isbn))
                counters.FlaggedNoIsbn++;

            // A book already in the library, matched before the import began, or one this import added under the
            // same ISBN. Matching never looks at books this import added by title, so two ISBN-less books with one
            // title and day in one backup both come across.
            int? existingBookId = null;
            if (run.Matches.BookIds.TryGetValue(parsedBook.RowKey, out var matchedId))
                existingBookId = matchedId;
            else if (!string.IsNullOrWhiteSpace(parsedBook.Isbn) && run.AddedIsbns.TryGetValue(parsedBook.Isbn, out var addedId))
                existingBookId = addedId;

            try
            {
                var written = await WriteBookAsync(
                    caches, run, parsedBook, existingBookId, BookPictures.Of(fullImageList, thumbImageList), messages, ct);

                run.ResolvedBookIds[parsedBook.RowKey] = written.BookId;
                run.Fills.AddRange(written.Fills);
                if (written.State is not null)
                    run.States[written.BookId] = written.State;
                if (existingBookId is null)
                {
                    if (!string.IsNullOrWhiteSpace(parsedBook.Isbn))
                        run.AddedIsbns.TryAdd(parsedBook.Isbn, written.BookId);
                    counters.Imported++;
                }
                else if (written.Changed)
                    counters.Updated++;
                else
                    counters.Skipped++;

                // Said only here: where the earlier book failed, this one is added as a book of its own.
                if (existingBookId is not null && run.Matches.RepeatedIsbns.Contains(parsedBook.RowKey))
                    messages.Add(IsbnRepeated(parsedBook));
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                caches.ForgetUncommitted();
                _logger.LogError(ex, "Importing '{Title}' failed", parsedBook.Title);
                messages.Add(new ImportMessage(ImportMessageKind.BookFailed, Book: BookFill.BookName(parsedBook)));
            }
        }
        AddNotes(messages, caches);
    }

    private static void AddNotes(List<ImportMessage> messages, ImportLookupCaches caches) =>
        messages.AddRange(caches.Notes.Where(note => !messages.Contains(note)));

    /// <summary>
    /// What writing one backup book did, taken into the run only once it is committed: the library book, whether
    /// anything in it changed, what was filled in, and how a book that was in the library before the import now stands.
    /// </summary>
    private sealed record WrittenBook(int BookId, bool Changed, IReadOnlyList<ImportFill> Fills, LibraryBookState? State = null);

    /// <summary>
    /// Writes one backup book in one transaction: a new book, or what the policy gives <paramref name="existingBookId"/>.
    /// Pictures that cannot be saved are named and left out, and the book is written again without them: a failed
    /// statement may have ended the transaction, so the book is not continued in it.
    /// </summary>
    private async Task<WrittenBook> WriteBookAsync(
        ImportLookupCaches caches,
        ImportRun run,
        ParsedBook parsedBook,
        int? existingBookId,
        BookPictures pictures,
        List<ImportMessage> messages,
        CancellationToken ct)
    {
        if (existingBookId is { } keptId && run.Policy == ImportPolicy.AddNewOnly)
            return new WrittenBook(keptId, Changed: false, []);

        var pictureFailures = new List<ImportMessage>();
        while (true)
        {
            try
            {
                var written = await _factory.InTransactionAsync(async dbContext =>
                {
                    caches.ForgetUncommitted();
                    pictures.Saving = null;
                    return existingBookId is { } bookId
                        ? await UpdateExistingAsync(dbContext, caches, run, parsedBook, bookId, pictures, ct)
                        : await AddNewAsync(dbContext, caches, run, parsedBook, pictures, ct);
                }, ct);
                caches.KeepUncommitted();
                messages.AddRange(pictureFailures);
                return written;
            }
            catch (Exception ex) when (ex is not (OperationCanceledException or RetryLimitExceededException) && pictures.Saving is { } failed)
            {
                _logger.LogError(ex, "Pictures of '{Title}' could not be saved: {Kind}", parsedBook.Title, failed);
                pictureFailures.Add(new ImportMessage(failed, Book: BookFill.BookName(parsedBook)));
                pictures = pictures.Without(failed);
            }
        }
    }

    private static async Task<WrittenBook> AddNewAsync(
        BookDbContext dbContext, ImportLookupCaches caches, ImportRun run, ParsedBook parsedBook, BookPictures pictures, CancellationToken ct)
    {
        var book = await BuildBookEntityAsync(parsedBook, run.CollectionId, dbContext, caches, filledInto: null, ct);
        book.Added = parsedBook.DateEntered ?? DateTime.UtcNow;
        book.Updated = parsedBook.DateLastUpdated ?? DateTime.UtcNow;
        dbContext.Books.Add(book);
        await dbContext.SaveChangesAsync(ct);

        await AddContributorsAsync(dbContext, book.BookId, parsedBook, run.Roles, caches, ct);
        await AddCategoriesAsync(dbContext, book.BookId, parsedBook, caches, ct);
        await AddCoverImagesAsync(dbContext, book.BookId, pictures, primaryAllowed: true, ct);
        await AddThumbnailsAsync(dbContext, book.BookId, pictures, ct);
        return new WrittenBook(book.BookId, Changed: true, []);
    }

    /// <summary>
    /// Fills in or overwrites a book already in the library, or one this import added under the same ISBN. Filling in
    /// lists what it fills, for a book that was in the library before the import; one this import added is new, and is
    /// not listed.
    /// </summary>
    private static async Task<WrittenBook> UpdateExistingAsync(
        BookDbContext dbContext,
        ImportLookupCaches caches,
        ImportRun run,
        ParsedBook parsedBook,
        int bookId,
        BookPictures pictures,
        CancellationToken ct)
    {
        var existing = await dbContext.Books.AsTracking().FirstAsync(book => book.BookId == bookId, ct);
        var imported = await BuildBookEntityAsync(
            parsedBook, run.CollectionId, dbContext, caches, run.Policy == ImportPolicy.Overwrite ? null : existing, ct);
        if (run.Policy == ImportPolicy.Overwrite)
        {
            BookFill.Overwrite(existing, imported);
            if (dbContext.Entry(existing).State == EntityState.Unchanged) return new WrittenBook(bookId, Changed: false, []);
            existing.Updated = DateTime.UtcNow;
            await dbContext.SaveChangesAsync(ct);
            return new WrittenBook(bookId, Changed: true, []);
        }

        var name = BookFill.BookName(parsedBook);
        var fills = BookFill.FillEmpty(existing, imported)
            .Select(field => new ImportFill(parsedBook.RowKey, name, field, BookFill.ValueOf(field, parsedBook, run.CollectionName)!))
            .ToList();
        var state = run.States.GetValueOrDefault(bookId);
        if (state is not null)
            fills.AddRange(PlanLists(state, parsedBook, run.Roles, pictures));
        if (fills.Count == 0) return new WrittenBook(bookId, Changed: false, []);

        existing.Updated = DateTime.UtcNow;
        await dbContext.SaveChangesAsync(ct);
        if (state is null) return new WrittenBook(bookId, Changed: true, []);

        bool Fills(ImportFillField field) => fills.Any(fill => fill.Field == field);
        if (Fills(ImportFillField.Contributors))
            await AddContributorsAsync(dbContext, bookId, parsedBook, run.Roles, caches, ct);
        if (Fills(ImportFillField.Categories))
            await AddCategoriesAsync(dbContext, bookId, parsedBook, caches, ct);
        if (Fills(ImportFillField.CoverImages))
            await AddCoverImagesAsync(dbContext, bookId, pictures, primaryAllowed: !state.HasPrimaryImage, ct);
        if (Fills(ImportFillField.Thumbnails))
            await AddThumbnailsAsync(dbContext, bookId, pictures, ct);

        // A second backup row for the same book finds its lists no longer empty.
        return new WrittenBook(bookId, Changed: true, fills, state with
        {
            HasContributors = state.HasContributors || Fills(ImportFillField.Contributors),
            HasCategories = state.HasCategories || Fills(ImportFillField.Categories),
            HasCover = state.HasCover || Fills(ImportFillField.CoverImages),
            HasThumbnail = state.HasThumbnail || Fills(ImportFillField.Thumbnails),
            HasPrimaryImage = state.HasPrimaryImage || Fills(ImportFillField.CoverImages),
        });
    }

    /// <summary>
    /// The pictures a backup book comes across with. Its full images are its covers, or, where it has none, its
    /// thumbnails are, since Readerware's image editor does not make clear which of the two a picture is added as.
    /// </summary>
    private sealed class BookPictures(
        IReadOnlyList<(int ImageIndex, byte[] Data)> covers, IReadOnlyList<(int ImageIndex, byte[] Data)> thumbnails)
    {
        public IReadOnlyList<(int ImageIndex, byte[] Data)> Covers { get; } = covers;
        public IReadOnlyList<(int ImageIndex, byte[] Data)> Thumbnails { get; } = thumbnails;

        /// <summary>While pictures are being saved, the message that says they could not be; otherwise null.</summary>
        public ImportMessageKind? Saving { get; set; }

        public static BookPictures Of(
            List<(int ImageIndex, byte[] Data)>? fullImages, List<(int ImageIndex, byte[] Data)>? thumbnails) =>
            fullImages is { Count: > 0 } ? new(fullImages, thumbnails ?? []) : new(thumbnails ?? [], []);

        public BookPictures Without(ImportMessageKind failed) =>
            failed == ImportMessageKind.CoverImageFailed ? new([], Thumbnails) : new(Covers, []);
    }

    /// <summary>Writes a book's covers; only the first is primary, and none when the book has a primary image already.</summary>
    private static Task AddCoverImagesAsync(
        BookDbContext dbContext, int bookId, BookPictures pictures, bool primaryAllowed, CancellationToken ct) =>
        SavePicturesAsync(dbContext, pictures, ImportMessageKind.CoverImageFailed, pictures.Covers, image => new BookImage
        {
            BookId = bookId,
            ImageData = image.Data,
            MimeType = ImageHelpers.DetectMimeType(image.Data),
            // Readerware does not say which picture an index is, so every one is a cover.
            IsPrimary = image.ImageIndex == 0 && primaryAllowed,
            DisplayOrder = image.ImageIndex,
            BookImageTypeId = ImportImageTypes.Cover,
            Added = DateTime.UtcNow
        }, ct);

    /// <summary>Writes a book's thumbnails, never primary.</summary>
    private static Task AddThumbnailsAsync(BookDbContext dbContext, int bookId, BookPictures pictures, CancellationToken ct) =>
        SavePicturesAsync(dbContext, pictures, ImportMessageKind.ThumbnailImageFailed, pictures.Thumbnails, image => new BookImage
        {
            BookId = bookId,
            ImageData = image.Data,
            MimeType = ImageHelpers.DetectMimeType(image.Data),
            IsPrimary = false,
            DisplayOrder = 1000 + image.ImageIndex,
            BookImageTypeId = ImportImageTypes.Thumbnail,
            Added = DateTime.UtcNow
        }, ct);

    private static async Task SavePicturesAsync(
        BookDbContext dbContext, BookPictures pictures, ImportMessageKind failure,
        IReadOnlyList<(int ImageIndex, byte[] Data)> images, Func<(int ImageIndex, byte[] Data), BookImage> build, CancellationToken ct)
    {
        if (images.Count == 0) return;
        pictures.Saving = failure;
        dbContext.BookImages.AddRange(images.Select(build));
        await dbContext.SaveChangesAsync(ct);
        pictures.Saving = null;
    }

    /// <summary>
    /// Writes the backup's real volumes and chapters (a chapter or volume with nothing in it is Readerware's default
    /// and is left out), all in one save. A book that came across new gets them; a book matched to one
    /// already in the library gets them only when it has no volumes, and otherwise keeps its own and is named. With
    /// <see cref="ImportPolicy.AddNewOnly"/>, a book already in the library gets none.
    /// </summary>
    private async Task ImportVolumesAndChaptersAsync(
        ParsedBackup parsed,
        ImportRun run,
        List<ImportMessage> messages,
        CancellationToken ct)
    {
        var chaptersByVolume = parsed.Chapters.ToLookup(chapter => chapter.VolumeRowKey);
        var volumesByBook = RealVolumesByBook(parsed, chaptersByVolume);
        if (volumesByBook.Count == 0) return;

        await using var dbContext = await _factory.CreateDbContextAsync(ct);
        var booksWithVolumes = (await dbContext.BookVolumes.Select(volume => volume.BookId).Distinct().ToListAsync(ct)).ToHashSet();
        var titles = parsed.Books.GroupBy(book => book.RowKey).ToDictionary(group => group.Key, group => group.First().Title);
        var caches = new ImportLookupCaches();
        foreach (var rating in await dbContext.Ratings.ToListAsync(ct))
            caches.RatingCache[rating.Name] = rating.RatingId;
        var roles = await LoadRolesAsync(dbContext, ct);

        // Built apart from the context and added together, so the lookups and people created along the way (each
        // saved as it is made, as a book's are) never flush half a book's volumes.
        var volumes = new List<BookVolume>();
        var filled = new List<ImportFill>();
        foreach (var group in volumesByBook)
        {
            ct.ThrowIfCancellationRequested();
            if (!run.ResolvedBookIds.TryGetValue(group.Key, out var bookId))
                continue; // Book not imported — skip its volumes

            var wasInLibrary = run.States.ContainsKey(bookId);
            if (wasInLibrary && run.Policy == ImportPolicy.AddNewOnly)
                continue;

            if (booksWithVolumes.Contains(bookId))
            {
                messages.Add(new ImportMessage(
                    ImportMessageKind.VolumesKept,
                    Book: titles.TryGetValue(group.Key, out var title) && title.Length > 0
                        ? title
                        : group.Key.ToString(CultureInfo.InvariantCulture)));
                continue;
            }

            foreach (var parsedVolume in group)
            {
                var volume = new BookVolume { BookId = bookId, VolumeNumber = parsedVolume.VolumeNumber, Title = parsedVolume.Title };
                foreach (var parsedChapter in chaptersByVolume[parsedVolume.VolumeRowKey])
                    volume.Chapters.Add(await BuildChapterAsync(dbContext, caches, roles, parsedChapter, ct));
                volumes.Add(volume);
            }
            booksWithVolumes.Add(bookId);
            if (wasInLibrary)
                filled.Add(VolumesFill(group.Key, parsed, group.ToList(), chaptersByVolume));
        }
        AddNotes(messages, caches);

        dbContext.BookVolumes.AddRange(volumes);
        await dbContext.SaveChangesAsync(ct);
        run.Fills.AddRange(filled);
    }

    private static async Task<BookChapter> BuildChapterAsync(
        BookDbContext db, ImportLookupCaches caches, ContributorRoleLookup roles, ParsedChapter parsed, CancellationToken ct)
    {
        var chapter = new BookChapter
        {
            ChapterNumber = parsed.ChapterNumber,
            Title = parsed.Title,
            RatingId = await GetOrCreateLookupAsync(db, caches, caches.RatingCache, parsed.RatingName,
                name => new Rating { Name = name }, rating => rating.RatingId, db.Ratings, ct),
            Favorite = parsed.Favorite,
            ReadCount = parsed.ReadCount,
            Comments = parsed.Comments,
            MediaLink = parsed.MediaLink,
        };
        var people = await ResolveContributorsAsync(
            db, caches, roles, (parsed.People ?? []).Select(person => (person.Role, person.DisplayName)), ct);
        foreach (var (personId, roleId) in people.Distinct())
            chapter.Contributors.Add(new BookChapterContributor { PersonId = personId, ContributorRoleId = roleId });
        return chapter;
    }

    // Borrowers are written in one save, then loans in another, so a loan write that fails leaves the borrowers in
    // and a second import completes the loans: a borrower already in the library is matched, never added again.
    private async Task ImportBorrowersAndLoansAsync(
        ParsedBackup parsed,
        ImportRun run,
        ImportCounters counters,
        List<ImportMessage> messages,
        CancellationToken ct)
    {
        Dictionary<int, int> borrowerIds;
        try
        {
            borrowerIds = await ImportBorrowersAsync(parsed.Borrowers, counters, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Borrower import failed");
            messages.Add(new ImportMessage(ImportMessageKind.BorrowersFailed));
            return;
        }

        try
        {
            await ImportLoansAsync(parsed, run, borrowerIds, counters, messages, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Loan import failed");
            messages.Add(new ImportMessage(ImportMessageKind.LoansFailed));
        }
    }

    /// <summary>
    /// Adds the backup's borrowers and returns each one's id by its backup row key. A borrower already in the library
    /// is reused: by its Readerware ID, or, with none, by first name, last name and email together. Each library
    /// borrower answers for one backup borrower at most, so two with one ID stay two.
    /// </summary>
    private async Task<Dictionary<int, int>> ImportBorrowersAsync(
        IReadOnlyList<ParsedBorrower> parsedBorrowers, ImportCounters counters, CancellationToken ct)
    {
        if (parsedBorrowers.Count == 0) return [];

        await using var dbContext = await _factory.CreateDbContextAsync(ct);
        var borrowerIds = MatchBorrowers(await dbContext.Borrowers.AsNoTracking().ToListAsync(ct), parsedBorrowers);
        var added = new List<(int RowKey, Borrower Borrower)>();

        foreach (var parsed in parsedBorrowers)
        {
            if (borrowerIds.ContainsKey(parsed.RowKey))
                continue;

            var borrower = new Borrower
            {
                StatusId = parsed.StatusId,
                FirstName = parsed.FirstName,
                LastName = parsed.LastName,
                BorrowerExternalId = parsed.BorrowerExternalId,
                Organization = parsed.Organization,
                Address1 = parsed.Address1,
                Address2 = parsed.Address2,
                City = parsed.City,
                State = parsed.State,
                PostalCode = parsed.PostalCode,
                Phone1 = parsed.Phone1,
                Phone2 = parsed.Phone2,
                Email = parsed.Email,
                Fax = parsed.Fax,
            };
            dbContext.Borrowers.Add(borrower);
            added.Add((parsed.RowKey, borrower));
        }

        await dbContext.SaveChangesAsync(ct);
        foreach (var (rowKey, borrower) in added)
            borrowerIds[rowKey] = borrower.BorrowerId;
        counters.BorrowersAdded += added.Count;
        counters.BorrowersAlreadyPresent += parsedBorrowers.Count - added.Count;
        return borrowerIds;
    }

    /// <summary>The library borrower each backup borrower already is, by the backup row key; the rest are new.</summary>
    private static Dictionary<int, int> MatchBorrowers(IReadOnlyList<Borrower> existing, IReadOnlyList<ParsedBorrower> parsedBorrowers)
    {
        var borrowerIds = new Dictionary<int, int>();
        var claimed = new HashSet<int>();
        foreach (var parsed in parsedBorrowers)
        {
            var match = existing.FirstOrDefault(borrower => !claimed.Contains(borrower.BorrowerId) && IsSameBorrower(borrower, parsed));
            if (match is null) continue;
            claimed.Add(match.BorrowerId);
            borrowerIds[parsed.RowKey] = match.BorrowerId;
        }
        return borrowerIds;
    }

    private static bool IsSameBorrower(Borrower borrower, ParsedBorrower parsed)
    {
        if (!string.IsNullOrEmpty(parsed.BorrowerExternalId))
            return Same(borrower.BorrowerExternalId, parsed.BorrowerExternalId);

        static bool Same(string? left, string? right) =>
            TextNormalization.IgnoreCaseAndComposition.Equals(left ?? string.Empty, right ?? string.Empty);
        return Same(borrower.FirstName, parsed.FirstName) && Same(borrower.LastName, parsed.LastName) && Same(borrower.Email, parsed.Email);
    }

    /// <summary>
    /// Adds the backup's loans, each to the book and borrower it names. A loan whose book or borrower did not come
    /// across is named and left out; one already in the library (same book, borrower and loaned date) is skipped. A
    /// loan given to a book that was in the library before the import is listed with the fills, whatever the policy.
    /// </summary>
    private async Task ImportLoansAsync(
        ParsedBackup parsed,
        ImportRun run,
        Dictionary<int, int> borrowerIds,
        ImportCounters counters,
        List<ImportMessage> messages,
        CancellationToken ct)
    {
        if (parsed.Loans.Count == 0) return;

        await using var dbContext = await _factory.CreateDbContextAsync(ct);
        var present = await dbContext.Loans
            .Select(loan => new { loan.BookId, loan.BorrowerId, loan.LoanedDate, loan.ReturnedDate })
            .ToListAsync(ct);
        var presentKeys = present.Select(loan => (loan.BookId, loan.BorrowerId, loan.LoanedDate)).ToHashSet();
        var openByBook = present.Where(loan => loan.ReturnedDate is null)
            .GroupBy(loan => loan.BookId).ToDictionary(group => group.Key, group => group.Count());
        var titles = parsed.Books.GroupBy(book => book.RowKey).ToDictionary(group => group.Key, group => group.First().Title);
        var borrowerNames = parsed.Borrowers.GroupBy(borrower => borrower.RowKey)
            .ToDictionary(group => group.Key, group => DisplayName(group.First()));

        string BookName(int rowKey) => titles.TryGetValue(rowKey, out var title) && title.Length > 0
            ? title
            : rowKey.ToString(CultureInfo.InvariantCulture);

        var newlyOpen = new Dictionary<int, int>();
        var filled = new Dictionary<int, List<ImportFillLoan>>();
        var alreadyPresent = 0;
        var addedCount = 0;
        foreach (var loan in parsed.Loans)
        {
            if (!run.ResolvedBookIds.TryGetValue(loan.BookRowKey, out var bookId))
            {
                messages.Add(new ImportMessage(
                    ImportMessageKind.LoanBookMissing, Book: BookName(loan.BookRowKey),
                    Value: borrowerNames.GetValueOrDefault(loan.BorrowerRowKey) ?? loan.BorrowerRowKey.ToString(CultureInfo.InvariantCulture)));
                continue;
            }
            if (!borrowerIds.TryGetValue(loan.BorrowerRowKey, out var borrowerId))
            {
                messages.Add(new ImportMessage(
                    ImportMessageKind.LoanBorrowerMissing, Book: BookName(loan.BookRowKey),
                    Value: loan.BorrowerRowKey.ToString(CultureInfo.InvariantCulture)));
                continue;
            }
            if (presentKeys.Contains((bookId, borrowerId, loan.LoanedDate)))
            {
                alreadyPresent++;
                continue;
            }

            dbContext.Loans.Add(new Loan
            {
                BookId = bookId,
                BorrowerId = borrowerId,
                LoanedDate = loan.LoanedDate,
                DueDate = loan.DueDate,
                ReturnedDate = loan.ReturnedDate,
                LoanExternalId = loan.LoanExternalId,
            });
            addedCount++;
            if (run.States.ContainsKey(bookId))
                AddLoanFill(filled, loan, parsed);
            if (loan.ReturnedDate is null)
            {
                openByBook[bookId] = openByBook.GetValueOrDefault(bookId) + 1;
                newlyOpen[bookId] = loan.BookRowKey;
            }
        }

        await dbContext.SaveChangesAsync(ct);
        counters.LoansAdded += addedCount;
        counters.LoansAlreadyPresent += alreadyPresent;
        run.Fills.AddRange(LoanFills(filled, parsed));

        // Check-out in the app allows one copy out at a time, so a book with several out is said so.
        foreach (var (_, rowKey) in newlyOpen.Where(pair => openByBook[pair.Key] > 1))
            messages.Add(new ImportMessage(ImportMessageKind.MoreThanOneCopyOut, Book: BookName(rowKey)));
    }

    private static string DisplayName(ParsedBorrower borrower) =>
        $"{borrower.FirstName} {borrower.LastName}".Trim() is { Length: > 0 } name
            ? name
            : borrower.Organization ?? borrower.RowKey.ToString(CultureInfo.InvariantCulture);

    // PersonCache is intentionally not populated here — people may be numerous and are
    // not needed for every batch. AddContributorsAsync lazy-loads it on first call.
    private static async Task PreloadCachesAsync(
        BookDbContext db,
        ImportLookupCaches caches,
        CancellationToken ct)
    {
        foreach (var p in await db.Publishers.ToListAsync(ct))
            caches.PublisherCache[p.Name] = p.PublisherId;
        foreach (var s in await db.Series.ToListAsync(ct))
            caches.SeriesCache[s.Name] = s.SeriesId;
        foreach (var f in await db.Formats.ToListAsync(ct))
            caches.FormatCache[f.Name] = f.FormatId;
        foreach (var e in await db.Editions.ToListAsync(ct))
            caches.EditionCache[e.Name] = e.EditionId;
        foreach (var l in await db.Languages.ToListAsync(ct))
            caches.LanguageCache[l.Name] = l.LanguageId;
        foreach (var c in await db.Conditions.ToListAsync(ct))
            caches.ConditionCache[c.Name] = c.ConditionId;
        foreach (var loc in await db.Locations.ToListAsync(ct))
            caches.LocationCache[loc.Name] = loc.LocationId;
        foreach (var o in await db.Owners.ToListAsync(ct))
            caches.OwnerCache[o.Name] = o.OwnerId;
        foreach (var st in await db.Statuses.ToListAsync(ct))
            caches.StatusCache[st.Name] = st.StatusId;
        foreach (var src in await db.Sources.ToListAsync(ct))
            caches.SourceCache[src.Name] = src.SourceId;
        foreach (var pp in await db.PurchasePlaces.ToListAsync(ct))
            caches.PurchasePlaceCache[pp.Name] = pp.PurchasePlaceId;
        foreach (var r in await db.Ratings.ToListAsync(ct))
            caches.RatingCache[r.Name] = r.RatingId;
        foreach (var rl in await db.ReadingLevels.ToListAsync(ct))
            caches.ReadingLevelCache[rl.Name] = rl.ReadingLevelId;
        foreach (var cat in await db.Categories.ToListAsync(ct))
            caches.CategoryCache[cat.Name] = cat.CategoryId;
    }

    /// <summary>
    /// The book the backup describes, its names resolved to the library's rows, added where the library has none. With
    /// <paramref name="filledInto"/>, only the names of the fields that book lacks are, so no list gains a name nothing uses.
    /// </summary>
    private static async Task<Book> BuildBookEntityAsync(
        ParsedBook parsed,
        int collectionId,
        BookDbContext db,
        ImportLookupCaches caches,
        Book? filledInto,
        CancellationToken ct)
    {
        string? Needed(ImportFillField field, string? name) => filledInto is null || BookFill.IsEmpty(field, filledInto) ? name : null;

        var book = new Book
        {
            CollectionId = collectionId,
            Title = parsed.Title,
            Subtitle = parsed.Subtitle,
            AltTitle = parsed.AltTitle,
            Isbn = parsed.Isbn,
            AmazonAsin = parsed.AmazonAsin,
            PubPlace = parsed.PubPlace,
            PubDate = parsed.PubDate,
            CopyrightDate = parsed.CopyrightDate,
            Pages = parsed.Pages,
            Copies = parsed.Copies,
            SeriesNumber = parsed.SeriesNumber,
            Signed = parsed.Signed,
            OutOfPrint = parsed.OutOfPrint,
            Favorite = parsed.Favorite,
            Keywords = parsed.Keywords,
            Comments = parsed.Comments,
            BookInfo = parsed.BookInfo,
            ExternalId = parsed.ExternalId,
            MediaLink = parsed.MediaLink,
            PurchasePrice = parsed.PurchasePrice,
            PurchaseCurrency = parsed.PurchaseCurrency,
            ListPrice = parsed.ListPrice,
            ListPriceCurrency = parsed.ListPriceCurrency,
            PurchaseDate = parsed.PurchaseDate,
            ReadCount = parsed.ReadCount,
            DateLastRead = parsed.DateLastRead,
            Barcode = parsed.Barcode,
            UserNumber = parsed.UserNumber,
            SalePrice = parsed.SalePrice,
            SalePriceCurrency = parsed.SalePriceCurrency,
            SaleDate = parsed.SaleDate,
            BuyerWaiting = parsed.BuyerWaiting,

            // Library Classification
            Issn = parsed.Issn,
            Lccn = parsed.Lccn,
            DeweyDecimal = parsed.DeweyDecimal,
            CallNumber = parsed.CallNumber,

            // Physical
            Dimensions = parsed.Dimensions,
            Weight = parsed.Weight,
            WeightUnit = parsed.WeightUnit,

            // Valuation
            ItemValue = parsed.ItemValue,
            ValuationDate = parsed.ValuationDate,

            // Amazon Marketplace
            AmazonNewValue = parsed.AmazonNewValue,
            AmazonUsedValue = parsed.AmazonUsedValue,
            AmazonCollectibleValue = parsed.AmazonCollectibleValue,
            AmazonNewCount = parsed.AmazonNewCount,
            AmazonUsedCount = parsed.AmazonUsedCount,
            AmazonCollectibleCount = parsed.AmazonCollectibleCount,
            SalesRank = parsed.SalesRank,

            // Reading
            LexileLevel = parsed.LexileLevel,
            // Resolve FK names to DB entity IDs via get-or-create
            PublisherId = await GetOrCreateLookupAsync(db, caches, caches.PublisherCache, Needed(ImportFillField.Publisher, parsed.PublisherName),
                n => new Publisher { Name = n }, p => p.PublisherId, db.Publishers, ct),
            SeriesId = await GetOrCreateLookupAsync(db, caches, caches.SeriesCache, Needed(ImportFillField.Series, parsed.SeriesName),
                n => new Series { Name = n }, s => s.SeriesId, db.Series, ct),
            FormatId = await GetOrCreateLookupAsync(db, caches, caches.FormatCache, Needed(ImportFillField.Format, parsed.FormatName),
                n => new Format { Name = n }, f => f.FormatId, db.Formats, ct),
            EditionId = await GetOrCreateLookupAsync(db, caches, caches.EditionCache, Needed(ImportFillField.Edition, parsed.EditionName),
                n => new Edition { Name = n }, e => e.EditionId, db.Editions, ct),
            LanguageId = await GetOrCreateLookupAsync(db, caches, caches.LanguageCache, Needed(ImportFillField.Language, parsed.LanguageName),
                n => new Language { Name = n }, l => l.LanguageId, db.Languages, ct),
            RatingId = await GetOrCreateLookupAsync(db, caches, caches.RatingCache, Needed(ImportFillField.Rating, parsed.RatingName),
                n => new Rating { Name = n }, r => r.RatingId, db.Ratings, ct),
            ConditionId = await GetOrCreateLookupAsync(db, caches, caches.ConditionCache, Needed(ImportFillField.Condition, parsed.ConditionName),
                n => new Condition { Name = n }, c => c.ConditionId, db.Conditions, ct),
            CoverConditionId = await GetOrCreateLookupAsync(db, caches, caches.ConditionCache, Needed(ImportFillField.CoverCondition, parsed.CoverConditionName),
                n => new Condition { Name = n }, c => c.ConditionId, db.Conditions, ct),
            LocationId = await GetOrCreateLookupAsync(db, caches, caches.LocationCache, Needed(ImportFillField.Location, parsed.LocationName),
                n => new Location { Name = n }, l => l.LocationId, db.Locations, ct),
            OwnerId = await GetOrCreateLookupAsync(db, caches, caches.OwnerCache, Needed(ImportFillField.Owner, parsed.OwnerName),
                n => new Owner { Name = n }, o => o.OwnerId, db.Owners, ct),
            StatusId = await GetOrCreateLookupAsync(db, caches, caches.StatusCache, Needed(ImportFillField.Status, parsed.StatusName),
                n => new Status { Name = n }, s => s.StatusId, db.Statuses, ct),
            SourceId = await GetOrCreateLookupAsync(db, caches, caches.SourceCache, Needed(ImportFillField.Source, parsed.SourceName),
                n => new Source { Name = n }, s => s.SourceId, db.Sources, ct),
            PurchasePlaceId = await GetOrCreateLookupAsync(db, caches, caches.PurchasePlaceCache, Needed(ImportFillField.PurchasePlace, parsed.PurchasePlaceName),
                n => new PurchasePlace { Name = n }, p => p.PurchasePlaceId, db.PurchasePlaces, ct),
            ReadingLevelId = await GetOrCreateLookupAsync(db, caches, caches.ReadingLevelCache, Needed(ImportFillField.ReadingLevel, parsed.ReadingLevelName),
                n => new ReadingLevel { Name = n }, r => r.ReadingLevelId, db.ReadingLevels, ct)
        };

        return book;
    }

    private static async Task<int?> GetOrCreateLookupAsync<TEntity>(
        BookDbContext db,
        ImportLookupCaches caches,
        Dictionary<string, int> cache,
        string? name,
        Func<string, TEntity> factory,
        Func<TEntity, int> idSelector,
        DbSet<TEntity> dbSet,
        CancellationToken ct) where TEntity : class
    {
        if (string.IsNullOrWhiteSpace(name)) return null;
        if (cache.TryGetValue(name, out var id)) return id;

        // The unique index compares as the engine does, which on MySQL and MariaDB takes a name with and without its
        // accents as one, so the engine is asked before a row it would refuse is added.
        var composed = TextNormalization.ToComposedForm(name);
        var entity = await dbSet.FirstOrDefaultAsync(row => EF.Property<string>(row, nameof(Publisher.Name)) == composed, ct);
        if (entity is null)
        {
            entity = factory(name);
            dbSet.Add(entity);
            await db.SaveChangesAsync(ct);
        }
        else if (LibraryNameTwins.Note(name, db.Entry(entity).Property<string>(nameof(Publisher.Name)).CurrentValue) is { } note)
        {
            caches.Note(note);
        }
        var foundId = idSelector(entity);
        caches.AddUncommitted(cache, name, foundId);
        return foundId;
    }

    private sealed record ContributorRoleLookup(
        IReadOnlyDictionary<string, int> ByCode, IReadOnlyDictionary<string, int> ByDisplayName);

    private static async Task<ContributorRoleLookup> LoadRolesAsync(BookDbContext db, CancellationToken ct)
    {
        var roles = await db.ContributorRoles.AsNoTracking().ToListAsync(ct);
        return new ContributorRoleLookup(
            roles.ToDictionary(role => role.Code, role => role.ContributorRoleId, StringComparer.OrdinalIgnoreCase),
            roles.ToDictionary(role => role.DisplayName, role => role.ContributorRoleId, StringComparer.OrdinalIgnoreCase));
    }

    /// <summary>
    /// The library's people and roles for a role name and a person's name as the backup holds them, in order. A name
    /// is split and cleaned as a book's contributor is, a role hint in it wins over the given role, and a person
    /// the library lacks is added; a name without a role the library knows is left out.
    /// </summary>
    private static async Task<List<(int PersonId, int RoleId)>> ResolveContributorsAsync(
        BookDbContext db,
        ImportLookupCaches caches,
        ContributorRoleLookup roles,
        IEnumerable<(string RoleName, string DisplayName)> contributors,
        CancellationToken ct)
    {
        var resolved = new List<(int PersonId, int RoleId)>();

        // Use PersonCacheLoaded rather than Count == 0: an empty DB has Count == 0
        // after loading, so the count-based guard would re-run on every call.
        if (!caches.PersonCacheLoaded)
        {
            foreach (var person in await db.People.ToListAsync(ct))
                caches.PersonCache[person.DisplayName] = person.PersonId;
            caches.PersonCacheLoaded = true;
        }

        foreach (var (cleanDisplayName, roleId) in CleanContributors(roles, contributors))
        {
            if (!caches.PersonCache.TryGetValue(cleanDisplayName, out var personId))
            {
                var person = new Person
                {
                    DisplayName = cleanDisplayName,
                    SortName = PersonNameHelper.DeriveSortName(cleanDisplayName)
                };
                db.People.Add(person);
                await db.SaveChangesAsync(ct);
                personId = person.PersonId;
                caches.AddUncommitted(caches.PersonCache, cleanDisplayName, personId);
            }

            resolved.Add((personId, roleId));
        }

        return resolved;
    }

    /// <summary>
    /// Each person a role name and a name as the backup holds them stand for, split and cleaned, with the library role
    /// they take, in order: a role hint in the name wins over the given role, and a name without a role the library
    /// knows is left out.
    /// </summary>
    private static IEnumerable<(string DisplayName, int RoleId)> CleanContributors(
        ContributorRoleLookup roles, IEnumerable<(string RoleName, string DisplayName)> contributors)
    {
        foreach (var (roleName, displayName) in contributors)
        {
            foreach (var fragment in PersonNameHelper.SplitSquished(displayName))
            {
                var (cleanDisplayName, roleHint) = PersonNameHelper.ParseDisplayNameAndRoleHint(fragment);
                if (string.IsNullOrWhiteSpace(cleanDisplayName))
                    continue;

                int roleId = default;
                var roleHintResolved = !string.IsNullOrWhiteSpace(roleHint)
                    && (roles.ByCode.TryGetValue(roleHint, out roleId)
                        || roles.ByDisplayName.TryGetValue(roleHint, out roleId));

                if (!roleHintResolved
                    && !(roles.ByCode.TryGetValue(roleName, out roleId)
                        || roles.ByDisplayName.TryGetValue(roleName, out roleId)))
                {
                    continue;
                }

                yield return (cleanDisplayName, roleId);
            }
        }
    }

    private static async Task AddContributorsAsync(
        BookDbContext db,
        int bookId,
        ParsedBook parsed,
        ContributorRoleLookup roles,
        ImportLookupCaches caches,
        CancellationToken ct)
    {
        var resolved = await ResolveContributorsAsync(
            db, caches, roles, parsed.ResolvedContributors.Select(contributor => (contributor.Role, contributor.DisplayName)), ct);

        var sortOrder = 0;
        foreach (var (personId, roleId) in resolved)
        {
            sortOrder++;
            db.BookContributors.Add(new BookContributor
            {
                BookId = bookId,
                PersonId = personId,
                ContributorRoleId = roleId,
                SortOrder = sortOrder
            });
        }

        await db.SaveChangesAsync(ct);
    }

    /// <summary>Gives a book that has no categories the backup's: names the library holds as one give it that one once.</summary>
    private static async Task AddCategoriesAsync(
        BookDbContext db,
        int bookId,
        ParsedBook parsed,
        ImportLookupCaches caches,
        CancellationToken ct)
    {
        var categoryIds = new HashSet<int>();
        foreach (var categoryName in parsed.ResolvedCategoryNames)
        {
            if (!caches.CategoryCache.TryGetValue(categoryName, out var categoryId))
            {
                var category = new Category { Name = categoryName };
                db.Categories.Add(category);
                await db.SaveChangesAsync(ct);
                categoryId = category.CategoryId;
                caches.AddUncommitted(caches.CategoryCache, categoryName, categoryId);
            }
            categoryIds.Add(categoryId);
        }

        db.BookCategories.AddRange(categoryIds.Select(categoryId => new BookCategory { BookId = bookId, CategoryId = categoryId }));
        await db.SaveChangesAsync(ct);
    }
}
