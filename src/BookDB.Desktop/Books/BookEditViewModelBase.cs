using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using BookDB.Data.Interfaces;
using BookDB.Desktop.Shell;
using BookDB.Desktop.Library;
using BookDB.Desktop.Loans;
using BookDB.Desktop.Lookups;
using BookDB.Desktop.Messages;
using BookDB.Desktop.Windows;
using BookDB.Logic.Books;
using BookDB.Logic.Library;
using BookDB.Logic.Lookups;
using BookDB.Models.Entities;
using BookDB.Models.Interfaces;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Serilog;

namespace BookDB.Desktop.Books;

public abstract partial class BookEditViewModelBase : ObservableObject
{
    protected readonly IBookService _bookService;
    protected readonly ILookupService _lookupService;
    protected readonly IFilePickerService _filePickerService;
    protected readonly IWindowService _windowService;
    private readonly IRemoteWriteGuard _writeGuard;
    private readonly IConnectionHealthMonitor _connectionMonitor;
    private readonly IConnectionFailureClassifier _connectionClassifier;
    private readonly IDefaultCurrencyService _defaultCurrencyService;
    private string? _defaultCurrency;
    private bool _loadingInProgress;
    private bool _suppressContributorDirty;

    [ObservableProperty] private Book? _currentBook;
    [ObservableProperty] private bool _hasUnsavedChanges;

    /// <summary>The form is disabled then: text typed during the write would be taken for saved.</summary>
    [ObservableProperty] private bool _isSaving;

    public ImageEditorViewModel ImageEditor { get; }

    // Basic Info tab
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    [ObservableProperty] private string _editTitle = string.Empty;
    [ObservableProperty] private string _editSubtitle = string.Empty;
    [ObservableProperty] private string _editAltTitle = string.Empty;
    [ObservableProperty] private int? _editPublisherId;
    [ObservableProperty] private string _editPubDate = string.Empty;
    [ObservableProperty] private int? _editFormatId;
    [ObservableProperty] private int? _editEditionId;
    [ObservableProperty] private int? _editLanguageId;
    [ObservableProperty] private int? _editSeriesId;
    [ObservableProperty] private string _editSeriesNumber = string.Empty;
    [ObservableProperty] private string _editIsbn = string.Empty;
    [ObservableProperty] private string _editExternalId = string.Empty;

    // Details tab
    public CountField EditPages { get; } = new(Localization.Resources.BookEditForm_Label_Pages);
    public CountField EditCopies { get; } = new(Localization.Resources.BookEditForm_Label_Copies, initial: 1);
    public CountField EditReadCount { get; } = new(Localization.Resources.BookEditForm_Label_TimesRead, initial: 0);
    [ObservableProperty] private int? _editRatingId;
    [ObservableProperty] private int? _editConditionId;
    [ObservableProperty] private int? _editCoverConditionId;
    [ObservableProperty] private int? _editStatusId;
    [ObservableProperty] private int? _editReadingLevelId;
    [ObservableProperty] private string _editKeywords = string.Empty;
    [ObservableProperty] private string _editComments = string.Empty;
    [ObservableProperty] private string _editBookInfo = string.Empty;
    [ObservableProperty] private bool _editFavorite;
    [ObservableProperty] private bool _editSigned;
    [ObservableProperty] private bool _editOutOfPrint;

    // Acquisition tab
    [ObservableProperty] private int? _editPurchasePlaceId;
    public DateField EditPurchaseDate { get; } = new(Localization.Resources.BookEditForm_Label_PurchaseDate);
    public DateField EditSaleDate { get; } = new(Localization.Resources.BookEditForm_Label_SaleDate);
    [ObservableProperty] private bool _editBuyerWaiting;
    [ObservableProperty] private string _editCopyrightDate = string.Empty;
    [ObservableProperty] private string _editPubPlace = string.Empty;
    [ObservableProperty] private int? _editSourceId;

    public AmountField EditPurchasePrice { get; } = new(Localization.Resources.BookEditForm_Label_PurchasePrice);
    public AmountField EditListPrice { get; } = new(Localization.Resources.BookEditForm_Label_ListPrice);
    public AmountField EditSalePrice { get; } = new(Localization.Resources.BookEditForm_Label_SalePrice);

    // The currency fields whose text is the default filled in beside a typed price, not the user's own
    private readonly HashSet<CurrencyField> _holdsFilledDefault = [];

    // A book written and not read again: the library holds what the form held at the write, not this copy, until a read
    // replaces it. The message is what the user was told of a partial write; null when the write was whole.
    private (Book Book, string? Message)? _unreadWrite;
    private bool _fillingDefaultCurrency;

    public CurrencyField EditPurchaseCurrency { get; } = new() { AccessibleName = string.Format(Localization.Resources.CurrencyBox_For, Localization.Resources.BookEditForm_Label_PurchasePrice) };
    public CurrencyField EditListPriceCurrency { get; } = new() { AccessibleName = string.Format(Localization.Resources.CurrencyBox_For, Localization.Resources.BookEditForm_Label_ListPrice) };
    public CurrencyField EditSalePriceCurrency { get; } = new() { AccessibleName = string.Format(Localization.Resources.CurrencyBox_For, Localization.Resources.BookEditForm_Label_SalePrice) };

    // Contributors / misc tab
    [ObservableProperty] private int? _editLocationId;
    [ObservableProperty] private int? _editOwnerId;
    [ObservableProperty] private string _editMediaLink = string.Empty;
    [ObservableProperty] private bool _editDisplay = true;

    // Additional Info tab
    [ObservableProperty] private string? _issn;
    [ObservableProperty] private string? _lccn;
    [ObservableProperty] private string? _deweyDecimal;
    [ObservableProperty] private string? _callNumber;
    [ObservableProperty] private string? _barcode;
    [ObservableProperty] private string? _userNumber;
    [ObservableProperty] private string? _dimensions;
    public AmountField Weight { get; } = new(Localization.Resources.Label_Weight);
    [ObservableProperty] private string? _weightUnit;
    public AmountField ItemValue { get; } = new(Localization.Resources.Label_ItemValue);
    public DateField ValuationDate { get; } = new(Localization.Resources.Label_ValuationDate);
    public AmountField AmazonNewValue { get; } = new(Localization.Resources.Label_AmazonNew);
    public AmountField AmazonUsedValue { get; } = new(Localization.Resources.Label_AmazonUsed);
    public AmountField AmazonCollectibleValue { get; } = new(Localization.Resources.Label_AmazonCollectible);
    public CountField AmazonNewCount { get; } = new(string.Format(Localization.Resources.ImportFill_Field_Count, Localization.Resources.Label_AmazonNew));
    public CountField AmazonUsedCount { get; } = new(string.Format(Localization.Resources.ImportFill_Field_Count, Localization.Resources.Label_AmazonUsed));
    public CountField AmazonCollectibleCount { get; } = new(string.Format(Localization.Resources.ImportFill_Field_Count, Localization.Resources.Label_AmazonCollectible));
    public CountField SalesRank { get; } = new(Localization.Resources.Label_SalesRank);
    [ObservableProperty] private string? _lexileLevel;

    // Lookup collections for dropdowns
    public ObservableCollection<Format> Formats { get; } = [];
    public ObservableCollection<Publisher> Publishers { get; } = [];
    public ObservableCollection<Series> SeriesList { get; } = [];
    public ObservableCollection<Language> Languages { get; } = [];
    public ObservableCollection<Edition> Editions { get; } = [];
    public ObservableCollection<Rating> Ratings { get; } = [];
    public ObservableCollection<Condition> Conditions { get; } = [];
    public ObservableCollection<Status> Statuses { get; } = [];
    public ObservableCollection<Location> Locations { get; } = [];
    public ObservableCollection<Owner> Owners { get; } = [];
    public ObservableCollection<ReadingLevel> ReadingLevels { get; } = [];
    public ObservableCollection<PurchasePlace> PurchasePlaces { get; } = [];
    public ObservableCollection<Source> Sources { get; } = [];
    public IReadOnlyList<WeightUnitOption> WeightUnits { get; } = WeightUnitOption.Create();
    public ObservableCollection<CategorySelectionItem> CategoryRows { get; } = [];
    public ObservableCollection<ContributorRole> ContributorRoles { get; } = [];
    public ObservableCollection<ContributorRowViewModel> Contributors { get; } = [];

    /// <summary>Shared person type-ahead backing every contributor row (snapshot loaded with the lookups).</summary>
    public PersonSuggestionProvider PersonSuggestions { get; } = new();

    // Loan History tab — overridden in FullDetailsWindowViewModel with real data.
    // Base returns empty so BookDetailViewModel (which also uses BookEditForm) compiles cleanly.
    public virtual IEnumerable<LoanHistoryRowViewModel> LoanHistory => [];
    public virtual bool LoanHistoryIsEmpty => true;
    public virtual Task OnLoanHistoryTabActivatingAsync() => Task.CompletedTask;

    // Contents tab — only Full Details shows it, so the detail pane keeps the base's hidden, empty one.
    public virtual bool ShowsContents => false;
    public virtual IEnumerable<BookContentsVolumeViewModel> Contents => [];
    public virtual bool ContentsIsEmpty => true;

    protected BookEditViewModelBase(
        IBookService bookService,
        IBookImageService bookImageService,
        ILookupService lookupService,
        IFilePickerService filePickerService,
        IWindowService windowService,
        IRemoteWriteGuard writeGuard,
        IHttpClientFactory httpClientFactory,
        IConnectionHealthMonitor connectionMonitor,
        IConnectionFailureClassifier connectionClassifier,
        IDefaultCurrencyService defaultCurrencyService)
    {
        _bookService = bookService;
        _defaultCurrencyService = defaultCurrencyService;
        _lookupService = lookupService;
        _filePickerService = filePickerService;
        _windowService = windowService;
        _writeGuard = writeGuard;
        _connectionMonitor = connectionMonitor;
        _connectionClassifier = connectionClassifier;
        ImageEditor = new ImageEditorViewModel(bookImageService, filePickerService, httpClientFactory);
        ImageEditor.PropertyChanged += (_, _) =>
        {
            // Propagate image pending state into parent HasUnsavedChanges.
            // MarkDirty checks _loadingInProgress; image changes are never during loading.
            if (ImageEditor.HasPendingChanges)
                HasUnsavedChanges = true;
        };
        Contributors.CollectionChanged += OnContributorsCollectionChanged;
        CategoryRows.CollectionChanged += OnCategoryRowsCollectionChanged;
        foreach (var field in CurrencyFields)
            field.PropertyChanged += OnCurrencyFieldChanged;
        foreach (var field in ValueFields)
        {
            field.Edited += (_, _) => MarkDirty();
            field.PropertyChanged += OnValueFieldChanged;
        }
        foreach (var (price, currency) in PricesAndCurrencies)
            price.Edited += (_, _) => FollowPrice(price, currency);
    }

    private IEnumerable<(AmountField Price, CurrencyField Currency)> PricesAndCurrencies =>
        [(EditPurchasePrice, EditPurchaseCurrency), (EditListPrice, EditListPriceCurrency), (EditSalePrice, EditSalePriceCurrency)];

    private IEnumerable<CurrencyField> CurrencyFields => PricesAndCurrencies.Select(pair => pair.Currency);

    // In the form's order, so a refused save names them as the user meets them
    private IEnumerable<ValueField> ValueFields =>
    [
        EditPages, EditCopies, EditReadCount,
        EditPurchasePrice, EditListPrice, EditPurchaseDate, EditSalePrice, EditSaleDate,
        Weight, ItemValue, ValuationDate, AmazonNewValue, AmazonNewCount, AmazonUsedValue, AmazonUsedCount,
        AmazonCollectibleValue, AmazonCollectibleCount, SalesRank,
    ];

    // Shared by this base and its subclasses (BookDetail, FullDetails). Returns true when the failure was a
    // connection loss so callers can react (e.g. close a window that would otherwise sit blank).
    protected bool ReportIfConnectionLoss(Exception ex) =>
        _connectionMonitor.ReportIfConnectionLoss(_connectionClassifier, ex);

    [RelayCommand(CanExecute = nameof(CanSave))]
    protected virtual async Task SaveAsync()
    {
        if (CurrentBook == null) return;
        // The Save button is disabled then, but the unsaved-changes question offers Save too.
        if ((SaveRefusal() ?? ImageTypeRefusal()) is { } refusal)
        {
            await _windowService.ShowEditorMessageAsync(this, refusal);
            return;
        }

        string? failure;
        IsSaving = true;
        try
        {
            failure = await WriteAsync(CurrentBook);
        }
        finally
        {
            IsSaving = false;
        }
        // HasUnsavedChanges stays true, so the edits stay in the form and the close guard keeps the window open.
        if (failure is not null)
            await _windowService.ShowEditorMessageAsync(this, failure);
    }

    /// <summary>Writes the form to the library. Returns what to tell the user when it failed, or null.</summary>
    private async Task<string?> WriteAsync(Book original)
    {
        var bookId = original.BookId;
        var columnsWritten = false;
        var bookWritten = false;
        var stampedTimes = new List<DateTime>();
        try
        {
            // The write is wrapped so a mid-session connection loss prompts Retry / Discard instead of
            // silently dropping the edit; ordinary errors fall through to the catch below.
            var outcome = await _writeGuard.ExecuteAsync(async cancellationToken =>
            {
                var edited = original.CopyOfColumns();
                CopyEditFieldsToBook(edited);
                try
                {
                    await _bookService.UpdateBookAsync(edited, cancellationToken);
                }
                catch (BookChangedElsewhereException) when (stampedTimes.Count > 0)
                {
                    // An earlier attempt may have committed with its acknowledgement lost: the book then carries the
                    // time that attempt stamped, and holds this form's columns.
                    var stored = await _bookService.GetBookByIdAsync(bookId, cancellationToken);
                    if (stored is null || !stampedTimes.Contains(stored.Updated))
                        throw;
                    edited.Updated = stored.Updated;
                }
                catch (Exception) when (edited.Updated != original.Updated)
                {
                    // The service stamps the copy before it writes, and this failure may have come after the commit.
                    stampedTimes.Add(edited.Updated);
                    throw;
                }
                // The library's book now carries this write's time: a retry, or a save after a read that fails, starts
                // from it, not from the time this editor's own write replaced.
                original.Updated = edited.Updated;
                columnsWritten = true;
                var contributors = Contributors
                    .Where(r => !string.IsNullOrWhiteSpace(r.SearchText) && r.RoleId.HasValue)
                    .Select(r => r.ToEntry())
                    .ToList();
                await _bookService.UpdateBookContributorsAsync(bookId, contributors, cancellationToken);
                var categoryIds = CategoryRows.Where(r => r.IsSelected).Select(r => r.CategoryId).ToList();
                await _bookService.UpdateBookCategoriesAsync(bookId, categoryIds, cancellationToken);
                bookWritten = true;
                await ImageEditor.FlushPendingAsync(bookId);
            });

            if (outcome == WriteResult.Discarded)
            {
                // When the columns committed before the loss, a discard shows the library's book.
                if (columnsWritten)
                {
                    _unreadWrite = (original, PartlySaved(bookWritten));
                    WeakReferenceMessenger.Default.Send(new BookSavedMessage(bookId));
                }
                return await DiscardEditsAsync(mayKeepEdits: true);
            }
        }
        catch (BookChangedElsewhereException)
        {
            Log.Warning("Book {BookId} was not saved: it changed since it was read", bookId);
            // The form keeps the edits; a discard then shows the library's book, and a save again starts from it. A retry
            // after the columns were written is refused only for another editor's save, and the list and the panel are
            // told of the columns written.
            var outcome = columnsWritten
                ? await ReadAfterWriteAsync(original, PartlySaved(bookWritten))
                : await ReadBackAsync(bookId);
            if (!columnsWritten && outcome == ReadOutcome.Gone && ShowsBook(bookId))
                LetGoOfBook();
            return outcome == ReadOutcome.Gone ? null : Localization.Resources.BookEdit_SaveRefused_ChangedElsewhere;
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Failed to save book {BookId}", bookId);
            // The form stays as typed, but a discard must start from the columns now stored.
            if (columnsWritten)
                return await ReadAfterWriteAsync(original, PartlySaved(bookWritten), original.Updated) == ReadOutcome.Gone
                    ? null
                    : PartlySaved(bookWritten);
            return ex is DuplicateIsbnException duplicate
                ? string.Format(Localization.Resources.BookEdit_SaveFailed_DuplicateIsbn, duplicate.Isbn)
                : Localization.Resources.BookEdit_SaveFailed_Message;
        }

        HasUnsavedChanges = false;
        await ReadAfterWriteAsync(original, partialMessage: null, original.Updated);
        return null;
    }

    /// <summary>Reads the book just written, marking it unread when the read fails or finds another save than
    /// <paramref name="writtenTime"/>, and tells the list and the panel, whose copies are older than the library from the
    /// write on, read or not.</summary>
    private async Task<ReadOutcome> ReadAfterWriteAsync(Book original, string? partialMessage, DateTime? writtenTime = null)
    {
        var bookId = original.BookId;
        var outcome = await ReadBackAsync(bookId, writtenTime);
        if (outcome is ReadOutcome.Failed or ReadOutcome.SavedElsewhere)
            _unreadWrite = (original, partialMessage);
        else if (outcome == ReadOutcome.Gone && ShowsBook(bookId))
            LetGoOfBook();
        WeakReferenceMessenger.Default.Send(new BookSavedMessage(bookId));
        return outcome;
    }

    /// <summary>The book shown was written and has not been read since.</summary>
    protected bool ShowsAnUnreadBook => _unreadWrite is { } unread && ReferenceEquals(unread.Book, CurrentBook);

    /// <summary>
    /// Drops the edits for the book the library holds. A book written and not read since is read first: shown, it would
    /// pass for current, and a later save would write its older columns back. When it cannot be read, the edits stay
    /// if they may and the write was partial, and the message is returned; otherwise the editor lets go of the book.
    /// </summary>
    protected async Task<string?> DiscardEditsAsync(bool mayKeepEdits)
    {
        if (_unreadWrite is { } unread && ReferenceEquals(unread.Book, CurrentBook))
        {
            switch (await ReadBackAsync(unread.Book.BookId))
            {
                case ReadOutcome.Failed when mayKeepEdits && unread.Message is { } message:
                    return message;
                case ReadOutcome.Failed:
                case ReadOutcome.Gone:
                    LetGoOfBook();
                    return null;
            }
        }
        await RevertAsync();
        return null;
    }

    /// <summary>The editor shows no book: the one it had is gone from the library, or cannot be read after a write.</summary>
    protected abstract void LetGoOfBook();

    /// <summary>The editor still shows the book, and no other has been asked for in its place.</summary>
    protected virtual bool ShowsBook(int bookId) => CurrentBook?.BookId == bookId;

    private static string PartlySaved(bool bookWritten) => bookWritten
        ? Localization.Resources.BookEdit_SaveFailed_Images
        : Localization.Resources.BookEdit_SaveFailed_Partial;

    private enum ReadOutcome { Read, Gone, Failed, SavedElsewhere }

    // Also refreshes the navigation properties (Publisher, Format, …) shown beside the form.
    private async Task<ReadOutcome> ReadBackAsync(int bookId, DateTime? writtenTime = null)
    {
        // A currency filled in beside a price is stored now, so emptying the price later keeps it.
        _holdsFilledDefault.Clear();
        try
        {
            var refreshed = await _bookService.GetBookByIdAsync(bookId);
            _unreadWrite = null;
            if (refreshed is null)
                return ReadOutcome.Gone;
            // Another editor saved since this write: taken up beside a form that still holds this write, it would let the
            // next save pass the check and write over that save. Kept out, the editor's copy has it refused instead.
            if (writtenTime is { } time && refreshed.Updated != time)
                return ReadOutcome.SavedElsewhere;
            // Another book may have been selected while this one was read.
            if (ShowsBook(bookId))
                CurrentBook = refreshed;
            return ReadOutcome.Read;
        }
        catch (Exception ex)
        {
            // The caller decides what the book left unread may still show.
            ReportIfConnectionLoss(ex);
            Log.Error(ex, "Failed to read book {BookId} again", bookId);
            return ReadOutcome.Failed;
        }
    }

    // The connection may be what was lost, and the images are read from the library.
    protected async Task RevertAsync()
    {
        CopyBookToEditFields();
        try
        {
            await ImageEditor.ResetToSaved();
        }
        catch (Exception ex)
        {
            ReportIfConnectionLoss(ex);
            Log.Error(ex, "Failed to read the images of book {BookId} back after its edit was discarded", CurrentBook?.BookId);
        }
        HasUnsavedChanges = false;
    }

    private string? ImageTypeRefusal()
    {
        var conflicts = ImageEditor.TypesGivenToSeveralImages();
        return conflicts.Count == 0
            ? null
            : string.Format(Localization.Resources.BookEdit_SaveRefused_ImageTypes, string.Join(", ", conflicts));
    }

    private bool CanSave() => SaveRefusal() is null;

    /// <summary>Why the form as it stands cannot be saved, or null when it can.</summary>
    private string? SaveRefusal()
    {
        if (string.IsNullOrWhiteSpace(EditTitle))
            return Localization.Resources.BookEdit_SaveRefused_NoTitle;
        var invalid = ValueFields.Where(field => !field.IsValid).Select(field => field.Name)
            .Concat(CurrencyFields.Where(field => !field.IsValid).Select(field => field.AccessibleName))
            .ToList();
        return invalid.Count == 0
            ? null
            : string.Format(Localization.Resources.BookEdit_SaveRefused_Values, string.Join(", ", invalid));
    }

    // Named CancelEditAsync (not CancelAsync) so CommunityToolkit.Mvvm generates CancelEditCommand.
    // This keeps the AXAML binding name consistent: both BDV and FDW bind CancelEditCommand.
    // BDV overrides this method to add IsEditMode = false after calling base.CancelEditAsync().
    [RelayCommand]
    protected virtual async Task CancelEditAsync()
    {
        if (HasUnsavedChanges)
        {
            var result = await _windowService.ShowUnsavedChangesDialogAsync(EditTitle);
            if (result == UnsavedChangesResult.Save) { await SaveAsync(); return; }
            else if (result == UnsavedChangesResult.KeepEditing) { return; }
        }
        if (await DiscardEditsAsync(mayKeepEdits: HasUnsavedChanges) is { } kept)
            await _windowService.ShowEditorMessageAsync(this, kept);
    }

    [RelayCommand]
    private async Task OpenManageLookupsAsync(string? tabName)
    {
        await _windowService.ShowManageLookupsAsync(tabName);
    }

    /// <summary>
    /// Called by subclasses when a <see cref="Messages.LookupsChangedMessage"/> is received.
    /// Refreshes the Categories and PurchasePlaces collections so that items newly added
    /// via ManageLookupsWindow appear in the book edit form without requiring a re-open.
    /// </summary>
    protected async Task ReloadLookupsOnChangeAsync()
    {
        try
        {
            var reloadCats = await _lookupService.GetAllAsync<Category>();
            var keepSelected = CategoryRows.Where(r => r.IsSelected).Select(r => r.CategoryId).ToHashSet();
            var reloadSorted = reloadCats.OrderByDescending(c => keepSelected.Contains(c.CategoryId)).ThenBy(c => c.Name).ToList();
            CategoryRows.Clear();
            foreach (var c in reloadSorted)
            {
                var item = new CategorySelectionItem { CategoryId = c.CategoryId, Name = c.Name };
                item.IsSelected = keepSelected.Contains(c.CategoryId);
                CategoryRows.Add(item);
            }
            var purchasePlaces = await _lookupService.GetAllAsync<PurchasePlace>();
            // Read after the fetch, with no await before it is set again, so the id is the form's at the moment of the refill.
            var purchasePlaceId = EditPurchasePlaceId;
            Refill(PurchasePlaces, purchasePlaces);
            // The refill dropped what the combo showed; see ClearLookupChoices.
            _loadingInProgress = true;
            try
            {
                EditPurchasePlaceId = null;
                EditPurchasePlaceId = purchasePlaceId;
            }
            finally
            {
                _loadingInProgress = false;
            }
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Failed to reload lookup data after LookupsChangedMessage");
            ReportIfConnectionLoss(ex);
        }
    }

    /// <summary>
    /// Throws when a list cannot be read, and the editor must then not open: a save writes every list's choice, and one
    /// that was never shown would be saved as none.
    /// </summary>
    protected async Task LoadLookupsAsync()
    {
        await PopulateAsync(Formats, () => _lookupService.GetAllAsync<Format>());
        await PopulateAsync(Publishers, () => _lookupService.GetAllAsync<Publisher>());
        await PopulateAsync(SeriesList, () => _lookupService.GetAllAsync<Series>());
        await PopulateAsync(Languages, () => _lookupService.GetAllAsync<Language>());
        await PopulateAsync(Editions, () => _lookupService.GetAllAsync<Edition>());
        await PopulateAsync(Ratings, () => _lookupService.GetAllAsync<Rating>());
        await PopulateAsync(Conditions, () => _lookupService.GetAllAsync<Condition>());
        await PopulateAsync(Statuses, () => _lookupService.GetAllAsync<Status>());
        await PopulateAsync(Locations, () => _lookupService.GetAllAsync<Location>());
        await PopulateAsync(Owners, () => _lookupService.GetAllAsync<Owner>());
        await PopulateAsync(ReadingLevels, () => _lookupService.GetAllAsync<ReadingLevel>());
        await PopulateAsync(PurchasePlaces, () => _lookupService.GetAllAsync<PurchasePlace>());
        var cats = await _lookupService.GetAllAsync<Category>();
        CategoryRows.Clear();
        foreach (var c in cats.OrderBy(c => c.Name))
            CategoryRows.Add(new CategorySelectionItem { CategoryId = c.CategoryId, Name = c.Name });
        await PopulateAsync(Sources, () => _lookupService.GetAllAsync<Source>());
        await PopulateAsync(ContributorRoles, () => _lookupService.GetContributorRolesAsync());

        PersonSuggestions.LoadSnapshot(await _bookService.GetPeopleAsync());

        var defaultCurrency = await _defaultCurrencyService.GetAsync();
        _defaultCurrency = CurrencyCatalogue.IsCode(defaultCurrency) ? defaultCurrency : null;
        foreach (var field in CurrencyFields)
            field.ListFirst(_defaultCurrency is null ? [] : [_defaultCurrency]);
    }

    private static async Task PopulateAsync<T>(ObservableCollection<T> target, Func<Task<IReadOnlyList<T>>> fetch)
        => Refill(target, await fetch());

    private static void Refill<T>(ObservableCollection<T> target, IReadOnlyList<T> items)
    {
        target.Clear();
        foreach (var item in items) target.Add(item);
    }

    // Marked virtual so BookDetailViewModel can override to use its own _editingInProgress flag.
    protected virtual void CopyBookToEditFields()
    {
        if (CurrentBook == null) return;
        _loadingInProgress = true;
        try
        {
            ClearLookupChoices();
            CopyBasicInfoTabToFields();
            CopyDetailsTabToFields();
            CopyAcquisitionTabToFields();
            CopyContribsAndAdminTabToFields();
            CopyAdditionalInfoTabToFields();
        }
        finally
        {
            _loadingInProgress = false;
        }
        // Suppress the spurious dirty notification that fires when Avalonia's AutoCompleteBox
        // defers binding initialization until the Contributors tab is first rendered.
        // The flag is cleared after one Loaded-priority dispatcher cycle, which is guaranteed
        // to run after the tab's first layout pass.
        _suppressContributorDirty = true;
        Avalonia.Threading.Dispatcher.UIThread.Post(
            () => _suppressContributorDirty = false,
            Avalonia.Threading.DispatcherPriority.Loaded);
    }

    /// <summary>
    /// Called by ContributorsTabActivationBehavior when the Contributors tab is selected,
    /// BEFORE Avalonia renders the tab content. Sets the dirty suppression flag and schedules
    /// its clearance at ApplicationIdle priority — after all lazy tab rendering completes,
    /// including AutoCompleteBox binding initialization.
    /// </summary>
    public void OnContributorsTabActivating()
    {
        _suppressContributorDirty = true;
        Avalonia.Threading.Dispatcher.UIThread.Post(
            () => _suppressContributorDirty = false,
            Avalonia.Threading.DispatcherPriority.ApplicationIdle);
    }

    /// <summary>
    /// The detail pane's form outlives an edit, so <see cref="LoadLookupsAsync"/> refills the lists under combo boxes
    /// already on screen: a refill drops the item a combo shows without telling the view model, and setting the id
    /// it still holds raises no change. Cleared first, every choice the copy sets reaches its combo.
    /// </summary>
    private void ClearLookupChoices()
    {
        EditPublisherId = null;
        EditFormatId = null;
        EditEditionId = null;
        EditLanguageId = null;
        EditSeriesId = null;
        EditRatingId = null;
        EditConditionId = null;
        EditCoverConditionId = null;
        EditStatusId = null;
        EditReadingLevelId = null;
        EditPurchasePlaceId = null;
        EditSourceId = null;
        EditLocationId = null;
        EditOwnerId = null;
    }

    private void CopyBasicInfoTabToFields()
    {
        EditTitle = CurrentBook!.Title;
        Contributors.CollectionChanged -= OnContributorsCollectionChanged;
        foreach (var prev in Contributors)
            prev.PropertyChanged -= OnContributorRowPropertyChanged;
        Contributors.Clear();
        foreach (var bc in CurrentBook.Contributors.OrderBy(c => c.SortOrder))
        {
            var row = new ContributorRowViewModel(PersonSuggestions, bc.Person)
            {
                RoleId = bc.ContributorRoleId,
                IsNew = false
            };
            row.PropertyChanged += OnContributorRowPropertyChanged;
            Contributors.Add(row);
        }
        Contributors.CollectionChanged += OnContributorsCollectionChanged;
        EditSubtitle = CurrentBook.Subtitle ?? string.Empty;
        EditAltTitle = CurrentBook.AltTitle ?? string.Empty;
        EditPublisherId = CurrentBook.PublisherId;
        EditPubDate = CurrentBook.PubDate ?? string.Empty;
        EditFormatId = CurrentBook.FormatId;
        EditEditionId = CurrentBook.EditionId;
        EditLanguageId = CurrentBook.LanguageId;
        EditSeriesId = CurrentBook.SeriesId;
        EditSeriesNumber = SeriesNumberText.ForDisplay(CurrentBook.SeriesNumber);
        EditIsbn = CurrentBook.Isbn ?? string.Empty;
        EditExternalId = CurrentBook.ExternalId ?? string.Empty;
    }

    private void CopyDetailsTabToFields()
    {
        EditPages.Show(CurrentBook!.Pages);
        EditCopies.Show(CurrentBook.Copies);
        EditReadCount.Show(CurrentBook.ReadCount);
        EditRatingId = CurrentBook.RatingId;
        EditConditionId = CurrentBook.ConditionId;
        EditCoverConditionId = CurrentBook.CoverConditionId;
        EditStatusId = CurrentBook.StatusId;
        EditReadingLevelId = CurrentBook.ReadingLevelId;
        EditKeywords = CurrentBook.Keywords ?? string.Empty;
        EditComments = CurrentBook.Comments ?? string.Empty;
        EditBookInfo = CurrentBook.BookInfo ?? string.Empty;
        EditFavorite = CurrentBook.Favorite;
        EditSigned = CurrentBook.Signed;
        EditOutOfPrint = CurrentBook.OutOfPrint;
        var selectedIds = CurrentBook.Categories.Select(bc => bc.CategoryId).ToHashSet();
        var sorted = CategoryRows.OrderByDescending(r => selectedIds.Contains(r.CategoryId)).ThenBy(r => r.Name).ToList();
        CategoryRows.Clear();
        foreach (var r in sorted)
        {
            r.IsSelected = selectedIds.Contains(r.CategoryId);
            CategoryRows.Add(r);
        }
    }

    private void CopyAcquisitionTabToFields()
    {
        _holdsFilledDefault.Clear();
        EditPurchasePrice.Show(CurrentBook!.PurchasePrice);
        EditPurchaseCurrency.Load(CurrentBook.PurchaseCurrency);
        EditListPrice.Show(CurrentBook.ListPrice);
        EditListPriceCurrency.Load(CurrentBook.ListPriceCurrency);
        EditPurchasePlaceId = CurrentBook.PurchasePlaceId;
        EditPurchaseDate.Show(CurrentBook.PurchaseDate);
        EditSalePrice.Show(CurrentBook.SalePrice);
        EditSalePriceCurrency.Load(CurrentBook.SalePriceCurrency);
        ReshowPrices();
        EditSaleDate.Show(CurrentBook.SaleDate);
        EditBuyerWaiting = CurrentBook.BuyerWaiting;
        EditCopyrightDate = CurrentBook.CopyrightDate ?? string.Empty;
        EditPubPlace = CurrentBook.PubPlace ?? string.Empty;
        EditSourceId = CurrentBook.SourceId;
    }

    private void CopyContribsAndAdminTabToFields()
    {
        EditLocationId = CurrentBook!.LocationId;
        EditOwnerId = CurrentBook.OwnerId;
        EditMediaLink = CurrentBook.MediaLink ?? string.Empty;
        EditDisplay = CurrentBook.Display;
    }

    private void CopyAdditionalInfoTabToFields()
    {
        Issn = CurrentBook!.Issn;
        Lccn = CurrentBook.Lccn;
        DeweyDecimal = CurrentBook.DeweyDecimal;
        CallNumber = CurrentBook.CallNumber;
        Barcode = CurrentBook.Barcode;
        UserNumber = CurrentBook.UserNumber;
        Dimensions = CurrentBook.Dimensions;
        Weight.Show(CurrentBook.Weight);
        WeightUnit = CurrentBook.WeightUnit;
        ItemValue.Show(CurrentBook.ItemValue);
        ValuationDate.Show(CurrentBook.ValuationDate);
        AmazonNewValue.Show(CurrentBook.AmazonNewValue);
        AmazonUsedValue.Show(CurrentBook.AmazonUsedValue);
        AmazonCollectibleValue.Show(CurrentBook.AmazonCollectibleValue);
        AmazonNewCount.Show(CurrentBook.AmazonNewCount);
        AmazonUsedCount.Show(CurrentBook.AmazonUsedCount);
        AmazonCollectibleCount.Show(CurrentBook.AmazonCollectibleCount);
        SalesRank.Show(CurrentBook.SalesRank);
        LexileLevel = CurrentBook.LexileLevel;
    }

    protected void CopyEditFieldsToBook(Book book)
    {
        CopyBasicInfoTabFromFields(book);
        CopyDetailsTabFromFields(book);
        CopyAcquisitionTabFromFields(book);
        CopyContribsAndAdminTabFromFields(book);
        CopyAdditionalInfoTabFromFields(book);
    }

    private void CopyBasicInfoTabFromFields(Book book)
    {
        book.Title = EditTitle;
        book.Subtitle = EditSubtitle.NullIfEmpty();
        book.AltTitle = EditAltTitle.NullIfEmpty();
        book.PublisherId = EditPublisherId;
        book.PubDate = EditPubDate.NullIfEmpty();
        book.FormatId = EditFormatId;
        book.EditionId = EditEditionId;
        book.LanguageId = EditLanguageId;
        book.SeriesId = EditSeriesId;
        book.SeriesNumber = EditSeriesNumber.NullIfEmpty();
        book.Isbn = EditIsbn.NullIfEmpty();
        book.ExternalId = EditExternalId.NullIfEmpty();
    }

    private void CopyDetailsTabFromFields(Book book)
    {
        book.Pages = EditPages.Value;
        book.Copies = EditCopies.Value ?? 1;
        book.ReadCount = EditReadCount.Value ?? 0;
        book.RatingId = EditRatingId;
        book.ConditionId = EditConditionId;
        book.CoverConditionId = EditCoverConditionId;
        book.StatusId = EditStatusId;
        book.ReadingLevelId = EditReadingLevelId;
        book.Keywords = EditKeywords.NullIfEmpty();
        book.Comments = EditComments.NullIfEmpty();
        book.BookInfo = EditBookInfo.NullIfEmpty();
        book.Favorite = EditFavorite;
        book.Signed = EditSigned;
        book.OutOfPrint = EditOutOfPrint;
    }

    private void CopyAcquisitionTabFromFields(Book book)
    {
        book.PurchasePrice = EditPurchasePrice.Value;
        book.PurchaseCurrency = EditPurchaseCurrency.Code;
        book.ListPrice = EditListPrice.Value;
        book.ListPriceCurrency = EditListPriceCurrency.Code;
        book.PurchasePlaceId = EditPurchasePlaceId;
        book.PurchaseDate = EditPurchaseDate.Value;
        book.SalePrice = EditSalePrice.Value;
        book.SalePriceCurrency = EditSalePriceCurrency.Code;
        book.SaleDate = EditSaleDate.Value;
        book.BuyerWaiting = EditBuyerWaiting;
        book.CopyrightDate = EditCopyrightDate.NullIfEmpty();
        book.PubPlace = EditPubPlace.NullIfEmpty();
        book.SourceId = EditSourceId;
    }

    private void CopyContribsAndAdminTabFromFields(Book book)
    {
        book.LocationId = EditLocationId;
        book.OwnerId = EditOwnerId;
        book.MediaLink = EditMediaLink.NullIfEmpty();
        book.Display = EditDisplay;
    }

    private void CopyAdditionalInfoTabFromFields(Book book)
    {
        book.Issn = Issn.NullIfEmpty();
        book.Lccn = Lccn.NullIfEmpty();
        book.DeweyDecimal = DeweyDecimal.NullIfEmpty();
        book.CallNumber = CallNumber.NullIfEmpty();
        book.Barcode = Barcode.NullIfEmpty();
        book.UserNumber = UserNumber.NullIfEmpty();
        book.Dimensions = Dimensions.NullIfEmpty();
        book.Weight = Weight.Value;
        book.WeightUnit = WeightUnit;
        book.ItemValue = ItemValue.Value;
        book.ValuationDate = ValuationDate.Value;
        book.AmazonNewValue = AmazonNewValue.Value;
        book.AmazonUsedValue = AmazonUsedValue.Value;
        book.AmazonCollectibleValue = AmazonCollectibleValue.Value;
        book.AmazonNewCount = AmazonNewCount.Value;
        book.AmazonUsedCount = AmazonUsedCount.Value;
        book.AmazonCollectibleCount = AmazonCollectibleCount.Value;
        book.SalesRank = SalesRank.Value;
        book.LexileLevel = string.IsNullOrWhiteSpace(LexileLevel) ? null : LexileLevel.Trim();
    }

    // Marked virtual so BookDetailViewModel can override to add IsEditMode check.
    protected virtual void MarkDirty()
    {
        if (!_loadingInProgress)
            HasUnsavedChanges = true;
    }

    private void OnValueFieldChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ValueField.IsValid))
            SaveCommand.NotifyCanExecuteChanged();
    }

    private void OnCurrencyFieldChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(CurrencyField.Text))
        {
            MarkDirty();
            // The default filled in while a price is typed waits for the price box to be left: re-shown now, the
            // amount would change under the caret
            if (!_fillingDefaultCurrency)
            {
                _holdsFilledDefault.Remove((CurrencyField)sender!);
                ReshowPrices();
            }
        }
        else if (e.PropertyName == nameof(CurrencyField.IsValid))
            SaveCommand.NotifyCanExecuteChanged();
    }

    // A price typed beside an empty currency takes the library's default, and a price deleted again takes that default
    // with it; a book only opened is not changed
    private void FollowPrice(AmountField price, CurrencyField currency)
    {
        if (!price.IsValid) return;
        if (price.Value is null)
        {
            if (_holdsFilledDefault.Remove(currency))
                FillCurrency(currency, string.Empty);
        }
        else if (currency.Text.Length == 0 && _defaultCurrency is not null)
        {
            FillCurrency(currency, _defaultCurrency);
            _holdsFilledDefault.Add(currency);
        }
    }

    private void FillCurrency(CurrencyField currency, string text)
    {
        _fillingDefaultCurrency = true;
        try { currency.Text = text; }
        finally { _fillingDefaultCurrency = false; }
    }

    /// <summary>
    /// Shows each price with its currency's decimals (<see cref="PriceDisplay"/>): when a book is loaded, when a
    /// currency changes, and when a price box is left. The amounts are unchanged, so the book is not marked dirty.
    /// </summary>
    public void ReshowPrices()
    {
        foreach (var (price, currency) in PricesAndCurrencies.Where(pair => pair.Price.IsValid))
            price.Show(PriceDisplay.WithDecimalsOf(price.Value, currency.Code));
    }

    private void OnCategoryRowsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.NewItems != null)
            foreach (CategorySelectionItem item in e.NewItems)
                item.PropertyChanged += OnCategorySelectionItemChanged;
        if (e.OldItems != null)
            foreach (CategorySelectionItem item in e.OldItems)
                item.PropertyChanged -= OnCategorySelectionItemChanged;
    }

    private void OnCategorySelectionItemChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(CategorySelectionItem.IsSelected))
            MarkDirty();
    }

    private void OnContributorsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.NewItems != null)
            foreach (ContributorRowViewModel row in e.NewItems)
                row.PropertyChanged += OnContributorRowPropertyChanged;
        if (e.OldItems != null)
            foreach (ContributorRowViewModel row in e.OldItems)
                row.PropertyChanged -= OnContributorRowPropertyChanged;
        MarkDirty();
    }

    private void OnContributorRowPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (!_suppressContributorDirty)
            MarkDirty();
    }

    [RelayCommand]
    private void AddContributor()
    {
        // Default new rows to Author — rows without a role are skipped on save, so an
        // unset role would silently drop the typed name.
        var authorRole = ContributorRoles.FirstOrDefault(r => r.Code == "Author");
        Contributors.Add(new ContributorRowViewModel(PersonSuggestions)
        {
            IsNew = true,
            RoleId = authorRole?.ContributorRoleId
        });
    }

    [RelayCommand]
    private void RemoveContributor(ContributorRowViewModel row)
    {
        Contributors.Remove(row);
    }

    partial void OnEditTitleChanged(string value) => MarkDirty();
    partial void OnEditSubtitleChanged(string value) => MarkDirty();
    partial void OnEditAltTitleChanged(string value) => MarkDirty();
    partial void OnEditPublisherIdChanged(int? value) => MarkDirty();
    partial void OnEditPubDateChanged(string value) => MarkDirty();
    partial void OnEditFormatIdChanged(int? value) => MarkDirty();
    partial void OnEditEditionIdChanged(int? value) => MarkDirty();
    partial void OnEditLanguageIdChanged(int? value) => MarkDirty();
    partial void OnEditSeriesIdChanged(int? value) => MarkDirty();
    partial void OnEditSeriesNumberChanged(string value) => MarkDirty();
    partial void OnEditIsbnChanged(string value) => MarkDirty();
    partial void OnEditExternalIdChanged(string value) => MarkDirty();
    partial void OnEditRatingIdChanged(int? value) => MarkDirty();
    partial void OnEditConditionIdChanged(int? value) => MarkDirty();
    partial void OnEditCoverConditionIdChanged(int? value) => MarkDirty();
    partial void OnEditStatusIdChanged(int? value) => MarkDirty();
    partial void OnEditReadingLevelIdChanged(int? value) => MarkDirty();
    partial void OnEditKeywordsChanged(string value) => MarkDirty();
    partial void OnEditCommentsChanged(string value) => MarkDirty();
    partial void OnEditBookInfoChanged(string value) => MarkDirty();
    partial void OnEditFavoriteChanged(bool value) => MarkDirty();
    partial void OnEditSignedChanged(bool value) => MarkDirty();
    partial void OnEditOutOfPrintChanged(bool value) => MarkDirty();
    partial void OnEditPurchasePlaceIdChanged(int? value) => MarkDirty();
    partial void OnEditBuyerWaitingChanged(bool value) => MarkDirty();
    partial void OnEditCopyrightDateChanged(string value) => MarkDirty();
    partial void OnEditPubPlaceChanged(string value) => MarkDirty();
    partial void OnEditSourceIdChanged(int? value) => MarkDirty();
    partial void OnEditLocationIdChanged(int? value) => MarkDirty();
    partial void OnEditOwnerIdChanged(int? value) => MarkDirty();
    partial void OnEditMediaLinkChanged(string value) => MarkDirty();
    partial void OnEditDisplayChanged(bool value) => MarkDirty();
    partial void OnIssnChanged(string? value) => MarkDirty();
    partial void OnLccnChanged(string? value) => MarkDirty();
    partial void OnDeweyDecimalChanged(string? value) => MarkDirty();
    partial void OnCallNumberChanged(string? value) => MarkDirty();
    partial void OnBarcodeChanged(string? value) => MarkDirty();
    partial void OnUserNumberChanged(string? value) => MarkDirty();
    partial void OnDimensionsChanged(string? value) => MarkDirty();
    partial void OnWeightUnitChanged(string? value) => MarkDirty();
    partial void OnLexileLevelChanged(string? value) => MarkDirty();

}

// File-scoped extension helper — moved from BookDetailViewModel.cs
internal static class BookEditStringExtensions
{
    public static string? NullIfEmpty(this string? s) =>
        string.IsNullOrEmpty(s) ? null : s;
}
