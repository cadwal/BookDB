using System;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using Avalonia.Media;
using BookDB.Desktop.Theming;
using BookDB.Data.Interfaces;
using BookDB.Desktop.Cataloguing;
using BookDB.Desktop.Shell;
using BookDB.Desktop.Library;
using BookDB.Desktop.Loans;
using BookDB.Desktop.Localization;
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

public partial class BookDetailViewModel :
    BookEditViewModelBase,
    IRecipient<BookSelectedMessage>,
    IRecipient<BookSavedMessage>,
    IRecipient<LookupsChangedMessage>,
    IRecipient<ThemeAppliedMessage>,
    IRecipient<LoanChangedMessage>
{
    private readonly IMessenger _messenger;

    // The loan-status foreground is resolved imperatively from the palette, so the current badge kind is kept to
    // re-resolve it on a live flavour switch (see ApplyLoanStatusForeground / Receive(ThemeAppliedMessage)).
    private enum LoanBadge { None, Active, Overdue }
    private LoanBadge _loanBadge = LoanBadge.None;
    private readonly ILoanService _loanService;
    private readonly IRecatalogFlowService _recatalogFlow;

    // Set synchronously in Receive(BookSavedMessage) for the panel's own whole save, read back, so the
    // upcoming BookSelectedMessage (from list-row refresh) is suppressed before any
    // Dispatcher.Post callbacks can run and read a stale IsEditMode value.
    private bool _suppressNextBookSelectedForCurrentBook = false;

    // Tracks when CopyBookToEditFields is in progress so MarkDirty() can suppress
    // HasUnsavedChanges during field population.
    private bool _editingInProgress = false;

    // The latest load and its book: an older load that answers later is dropped.
    private int _loadNumber;
    private int? _wantedBookId;

    [ObservableProperty]
    private bool _isEditMode = false;

    // --- Read-only display properties (computed from CurrentBook) ---

    public string BookTitle => CurrentBook?.Title ?? string.Empty;
    public string? AuthorDisplay
    {
        get
        {
            if (CurrentBook == null) return null;
            var names = CurrentBook.Contributors
                .Where(c => c.ContributorRole?.Code == "Author")
                .OrderBy(c => c.SortOrder)
                .Select(c => c.Person?.DisplayName)
                .Where(n => n != null)
                .ToList();
            return names.Count > 0 ? string.Join(", ", names) : null;
        }
    }
    public string? PublisherDisplay => CurrentBook?.Publisher?.Name;
    public string? YearDisplay => CurrentBook?.PubDate;
    public string? FormatDisplay => CurrentBook?.Format?.Name;
    public string? SeriesDisplay => CurrentBook?.Series?.Name;
    public string? IsbnDisplay => CurrentBook?.Isbn;
    public string? PagesDisplay => CurrentBook?.Pages?.ToString();
    public string? RatingDisplay => CurrentBook?.Rating?.Name;
    public string? StatusDisplay => CurrentBook?.Status?.Name;

    public string? AltTitleDisplay => CurrentBook?.AltTitle;

    public string? SeriesWithNumberDisplay
    {
        get
        {
            if (CurrentBook?.Series == null) return null;
            var name = CurrentBook.Series.Name;
            var number = CurrentBook.SeriesNumber;
            return string.IsNullOrEmpty(number) ? name : $"{name} #{number}";
        }
    }

    public string? EditionDisplay => CurrentBook?.Edition?.Name;

    public string? LanguageDisplay => CurrentBook?.Language?.Name;

    public string? CategoryDisplay
    {
        get
        {
            if (CurrentBook == null) return null;
            var names = CurrentBook.Categories
                .Select(c => c.Category?.Name)
                .Where(n => n != null)
                .ToList();
            return names.Count > 0 ? string.Join(", ", names) : null;
        }
    }

    public string? PublisherYearDisplay
    {
        get
        {
            var pub = PublisherDisplay;
            var year = YearDisplay;
            if (string.IsNullOrEmpty(pub) && string.IsNullOrEmpty(year)) return null;
            if (string.IsNullOrEmpty(year)) return pub;
            if (string.IsNullOrEmpty(pub)) return year;
            return $"{pub}, {year}";
        }
    }

    public string? ConditionDisplay => CurrentBook?.Condition?.Name;

    public string? LocationDisplay => CurrentBook?.Location?.Name;

    public string? OwnerDisplay => CurrentBook?.Owner?.Name;

    public string? BookInfoDisplay => CurrentBook?.BookInfo;

    public bool HasAnyImage => ImageEditor.ImageTypeButtons.Any(b => b.Bitmap != null);

    // --- Loan display properties ---
    public bool IsLoanVisible { get; private set; }
    public string LoanStatusDisplay { get; private set; } = string.Empty;
    public IBrush LoanStatusForeground { get; private set; } = Brushes.Transparent;

    // --- Loan history (inline edit panel mirrors FullDetailsWindowViewModel) ---
    private readonly System.Collections.ObjectModel.ObservableCollection<LoanHistoryRowViewModel> _loanHistory = [];
    public override System.Collections.Generic.IEnumerable<LoanHistoryRowViewModel> LoanHistory => _loanHistory;
    public override bool LoanHistoryIsEmpty => _loanHistory.Count == 0;

    public override async Task OnLoanHistoryTabActivatingAsync()
    {
        if (CurrentBook == null) return;
        try
        {
            var history = await _loanService.GetLoanHistoryAsync(CurrentBook.BookId);
            _loanHistory.Clear();
            foreach (var row in history)
                _loanHistory.Add(LoanHistoryRowViewModel.FromLoanHistoryRow(row));
            OnPropertyChanged(nameof(LoanHistoryIsEmpty));
        }
        catch (Exception ex)
        {
            ReportIfConnectionLoss(ex);
            Log.Error(ex, "Failed to load loan history for book {BookId}", CurrentBook.BookId);
        }
    }

    public BookDetailViewModel(
        IMessenger messenger,
        IBookService bookService,
        IBookImageService bookImageService,
        ILookupService lookupService,
        IWindowService windowService,
        IFilePickerService filePickerService,
        IRemoteWriteGuard writeGuard,
        IHttpClientFactory httpClientFactory,
        ILoanService loanService,
        IConnectionHealthMonitor connectionMonitor,
        IConnectionFailureClassifier connectionClassifier,
        IRecatalogFlowService recatalogFlow,
        IDefaultCurrencyService defaultCurrencyService)
        : base(bookService, bookImageService, lookupService, filePickerService, windowService, writeGuard, httpClientFactory, connectionMonitor, connectionClassifier, defaultCurrencyService)
    {
        _messenger = messenger;
        _loanService = loanService;
        _recatalogFlow = recatalogFlow;
        _messenger.RegisterAll(this);
        PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(CurrentBook))
                NotifyDisplayPropertiesChanged();
        };
    }

    public void Receive(BookSavedMessage message)
    {
        if (CurrentBook == null) return;
        if (IsEditMode)
        {
            // Set at once, before any posted callback runs, so the list's reselect after replacing the row is not taken
            // for the user's. Only for this panel's own whole save, read back, which leaves the edit and reloads the
            // book itself: set on any other, the flag could outlive the reselect and swallow the user's next one.
            if (IsSaving && !HasUnsavedChanges && !ShowsAnUnreadBook && message.Value == CurrentBook.BookId)
                _suppressNextBookSelectedForCurrentBook = true;
            return;
        }
        // No book named: a change to many books, this one perhaps among them.
        if (message.Value != 0 && message.Value != CurrentBook.BookId) return;
        UIThreadHelper.PostAsync(ReloadAsync, "reload book after save");
    }

    // Posted, so another book may be on its way in by now, or the user may have begun an edit, which a reload never ends.
    private Task ReloadAsync() => IsEditMode ? Task.CompletedTask : LoadAsync(_wantedBookId, isReload: true);

    public void Receive(LookupsChangedMessage message)
    {
        // Only refresh when the edit form is open — no point reloading when in read-only mode.
        if (!IsEditMode) return;
        UIThreadHelper.PostAsync(() => ReloadLookupsOnChangeAsync(), "reload lookups after change");
    }

    public void Receive(LoanChangedMessage message)
    {
        // The loan badge and history are read-only, so refresh them even in edit mode (unlike a full
        // reload, which we skip while editing to protect unsaved field changes).
        if (CurrentBook == null || message.Value != CurrentBook.BookId) return;
        UIThreadHelper.PostAsync(() => RefreshLoanAsync(CurrentBook.BookId), "refresh loan after change");
    }

    public void Receive(BookSelectedMessage message)
    {
        UIThreadHelper.PostAsync(async () =>
        {
            // Suppress spurious re-selection triggered by list-row replacement after an
            // image save. Flag is set synchronously in Receive(BookSavedMessage) so it
            // is always visible before this Post callback executes.
            if (_suppressNextBookSelectedForCurrentBook &&
                (message.Value == null || message.Value == CurrentBook?.BookId))
            {
                _suppressNextBookSelectedForCurrentBook = false;
                return;
            }
            _suppressNextBookSelectedForCurrentBook = false;

            // Belt-and-suspenders: also guard on IsEditMode for same-book re-selects
            // that arrive outside the flag window.
            if (IsEditMode && (message.Value == null || message.Value == CurrentBook?.BookId))
                return;

            if (HasUnsavedChanges)
            {
                var canNavigate = await TryNavigateAwayAsync();
                if (!canNavigate) return;
            }
            await LoadBookAsync(message.Value);
            if (message.OpenInEditMode && CurrentBook != null && CurrentBook.BookId == message.Value)
                await EnterEditModeAsync();
        }, "load book on selection");
    }

    // --- Commands ---

    [RelayCommand]
    private async Task EnterEditModeAsync()
    {
        if (CurrentBook is not { BookId: var bookId }) return;
        Book? book;
        try
        {
            await LoadLookupsAsync();
            // An edit starts from the library's book: the one shown may be older than a write since, and a save writes
            // every column of the copy it starts from.
            book = await _bookService.GetBookByIdAsync(bookId);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Failed to read book {BookId} for editing", bookId);
            if (!ReportIfConnectionLoss(ex))
                await _windowService.ShowEditorMessageAsync(this, Resources.BookEdit_OpenFailed);
            return;
        }
        // Another book may have been selected while the lists were read, and still be on its way: its read would end
        // this edit, and drop what was typed meanwhile.
        if (!ShowsBook(bookId)) return;
        if (book is null)
        {
            ShowNoBook();
            return;
        }

        CurrentBook = book;
        CopyBookToEditFields();
        IsEditMode = true;
        HasUnsavedChanges = false;
        await ImageEditor.ResetToSaved();
    }

    // A load sets the book it wants at once, and the book only once it has been read.
    protected override bool ShowsBook(int bookId) => base.ShowsBook(bookId) && _wantedBookId == bookId;

    protected override async Task SaveAsync()
    {
        if (CurrentBook == null) return;
        var bookId = CurrentBook.BookId; // capture before await — CurrentBook may be reassigned
        await base.SaveAsync();
        // Only exit edit mode if the base save actually cleared unsaved changes
        if (!HasUnsavedChanges)
        {
            IsEditMode = false;
            // Another book may have been selected while this one was written.
            if (ShowsBook(bookId))
                await LoadBookAsync(bookId);
        }
    }

    protected override async Task CancelEditAsync()
    {
        var hadUnsavedChanges = HasUnsavedChanges;
        await base.CancelEditAsync();
        // base.CancelEditAsync returns early (without clearing HasUnsavedChanges) on KeepEditing.
        // If there were unsaved changes and HasUnsavedChanges is still true after base returns,
        // the user chose KeepEditing — do NOT flip IsEditMode.
        if (hadUnsavedChanges && HasUnsavedChanges)
            return; // User chose KeepEditing
        IsEditMode = false;
        NotifyDisplayPropertiesChanged(); // recompute HasAnyImage after edit session
    }

    protected override void MarkDirty()
    {
        if (!_editingInProgress && IsEditMode)
            base.MarkDirty();
    }

    protected override void CopyBookToEditFields()
    {
        _editingInProgress = true;
        try { base.CopyBookToEditFields(); }
        finally { _editingInProgress = false; }
    }

    [RelayCommand]
    private async Task OpenFullDetails()
    {
        if (CurrentBook != null)
            await _windowService.OpenFullDetailsWindowAsync(CurrentBook.BookId);
    }

    [RelayCommand]
    private async Task RecatalogAsync()
    {
        if (CurrentBook == null) return;

        try
        {
            await _recatalogFlow.RecatalogAsync(
                [new RecatalogCandidate(CurrentBook.BookId, CurrentBook.Title, CurrentBook.Isbn)]);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Failed to start re-catalog for book {BookId}", CurrentBook?.BookId);
        }
    }

    // --- Methods ---

    public Task LoadBookAsync(int? bookId) => LoadAsync(bookId, isReload: false);

    protected override void LetGoOfBook() => ShowNoBook();

    private void ShowNoBook()
    {
        CurrentBook = null;
        IsEditMode = false;
        HasUnsavedChanges = false;
        IsLoanVisible = false;
        LoanStatusDisplay = string.Empty;
        _loanBadge = LoanBadge.None;
        ApplyLoanStatusForeground();
        _loanHistory.Clear();
        OnPropertyChanged(nameof(LoanHistoryIsEmpty));
        ImageEditor.ClearForNoBook();
        NotifyDisplayPropertiesChanged();
    }

    private async Task LoadAsync(int? bookId, bool isReload)
    {
        var loadNumber = ++_loadNumber;
        _wantedBookId = bookId;
        bool IsDropped() => loadNumber != _loadNumber || (isReload && IsEditMode);

        if (bookId == null)
        {
            ShowNoBook();
            return;
        }

        var bookRead = false;
        try
        {
            var book = await _bookService.GetBookByIdAsync(bookId.Value);
            if (IsDropped()) return;
            bookRead = true;
            if (book == null)
            {
                ShowNoBook();
                return;
            }

            CurrentBook = book;
            IsEditMode = false;
            HasUnsavedChanges = false;
            _loanHistory.Clear();
            OnPropertyChanged(nameof(LoanHistoryIsEmpty));

            var loan = await _loanService.GetActiveLoanAsync(book.BookId);
            if (IsDropped()) return;
            ApplyActiveLoan(loan);

            await ImageEditor.LoadForBookAsync(book);
            if (IsDropped()) return;

            NotifyDisplayPropertiesChanged();

            // Eagerly load loan history so the tab shows current data when the book changes
            // (tab-activation event does not re-fire when the book switches while tab stays open)
            var history = await _loanService.GetLoanHistoryAsync(book.BookId);
            if (IsDropped()) return;
            _loanHistory.Clear();
            foreach (var row in history)
                _loanHistory.Add(LoanHistoryRowViewModel.FromLoanHistoryRow(row));
            OnPropertyChanged(nameof(LoanHistoryIsEmpty));
        }
        catch (Exception ex)
        {
            ReportIfConnectionLoss(ex);
            Log.Error(ex, "Failed to load book {BookId}", bookId);
            // The book still shown is not the one selected, or is older than the library.
            if (!bookRead && !IsDropped()) ShowNoBook();
        }
    }

    public async Task<bool> TryNavigateAwayAsync()
    {
        if (!HasUnsavedChanges) return true;

        var result = await _windowService.ShowUnsavedChangesDialogAsync(BookTitle);
        return result switch
        {
            UnsavedChangesResult.Save => await TrySaveAsync(),
            UnsavedChangesResult.Discard => true,
            _ => false // KeepEditing
        };
    }

    /// <summary>Drops the edit without asking, and with it the book when a write left it unread and it still cannot be
    /// read. It never fails: the images are read back, from a server that may be down.</summary>
    public async Task DiscardEditAsync()
    {
        try
        {
            await DiscardEditsAsync(mayKeepEdits: false);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Failed to read book {BookId} back after its edit was discarded", CurrentBook?.BookId);
            ReportIfConnectionLoss(ex);
        }
        HasUnsavedChanges = false;
        IsEditMode = false;
        NotifyDisplayPropertiesChanged();
    }

    // A save that failed or was refused has said so, and leaves the changes unsaved.
    private async Task<bool> TrySaveAsync()
    {
        await SaveAsync();
        return !HasUnsavedChanges;
    }

    private void NotifyDisplayPropertiesChanged()
    {
        OnPropertyChanged(nameof(BookTitle));
        OnPropertyChanged(nameof(AuthorDisplay));
        OnPropertyChanged(nameof(PublisherDisplay));
        OnPropertyChanged(nameof(YearDisplay));
        OnPropertyChanged(nameof(PublisherYearDisplay));
        OnPropertyChanged(nameof(FormatDisplay));
        OnPropertyChanged(nameof(SeriesDisplay));
        OnPropertyChanged(nameof(IsbnDisplay));
        OnPropertyChanged(nameof(PagesDisplay));
        OnPropertyChanged(nameof(RatingDisplay));
        OnPropertyChanged(nameof(StatusDisplay));
        OnPropertyChanged(nameof(AltTitleDisplay));
        OnPropertyChanged(nameof(SeriesWithNumberDisplay));
        OnPropertyChanged(nameof(EditionDisplay));
        OnPropertyChanged(nameof(LanguageDisplay));
        OnPropertyChanged(nameof(CategoryDisplay));
        OnPropertyChanged(nameof(ConditionDisplay));
        OnPropertyChanged(nameof(LocationDisplay));
        OnPropertyChanged(nameof(OwnerDisplay));
        OnPropertyChanged(nameof(BookInfoDisplay));
        OnPropertyChanged(nameof(HasAnyImage));
        OnPropertyChanged(nameof(IsLoanVisible));
        OnPropertyChanged(nameof(LoanStatusDisplay));
        OnPropertyChanged(nameof(LoanStatusForeground));
    }

    // Re-reads the active loan and loan history for a book already on screen (a check-out/in from the
    // list), without touching editable fields — safe to run while the edit form is open.
    private async Task RefreshLoanAsync(int bookId)
    {
        try
        {
            var loan = await _loanService.GetActiveLoanAsync(bookId);
            if (CurrentBook?.BookId != bookId) return;
            ApplyActiveLoan(loan);
            OnPropertyChanged(nameof(IsLoanVisible));
            OnPropertyChanged(nameof(LoanStatusDisplay));
            OnPropertyChanged(nameof(LoanStatusForeground));

            var history = await _loanService.GetLoanHistoryAsync(bookId);
            if (CurrentBook?.BookId != bookId) return;
            _loanHistory.Clear();
            foreach (var row in history)
                _loanHistory.Add(LoanHistoryRowViewModel.FromLoanHistoryRow(row));
            OnPropertyChanged(nameof(LoanHistoryIsEmpty));
        }
        catch (Exception ex)
        {
            ReportIfConnectionLoss(ex);
            Log.Error(ex, "Failed to refresh loan for book {BookId}", bookId);
        }
    }

    private void ApplyActiveLoan((string DisplayName, DateTime? DueDate)? loan)
    {
        if (loan == null)
        {
            IsLoanVisible = false;
            LoanStatusDisplay = string.Empty;
            _loanBadge = LoanBadge.None;
        }
        else
        {
            var (name, dueDate) = loan.Value;
            bool isOverdue = dueDate.HasValue && dueDate.Value.Date < DateTime.UtcNow.Date;
            IsLoanVisible = true;
            LoanStatusDisplay = isOverdue
                ? string.Format(Resources.BookDetail_OverdueStatus_Format, name)
                : string.Format(Resources.BookDetail_LoanStatus_Format, name, dueDate?.ToLocalTime().ToShortDateString() ?? string.Empty);
            _loanBadge = isOverdue ? LoanBadge.Overdue : LoanBadge.Active;
        }
        ApplyLoanStatusForeground();
    }

    // Resolves the loan-status foreground from the palette for the current badge kind — called both when the loan
    // state changes and when the theme flavour changes, so the colour follows a live switch.
    private void ApplyLoanStatusForeground() =>
        LoanStatusForeground = _loanBadge switch
        {
            LoanBadge.Overdue => Palette.Brush("BrushWarning", Brushes.Orange),
            LoanBadge.Active  => Palette.Brush("BrushTextSecondary", Brushes.Gray),
            _                 => Brushes.Transparent,
        };

    public void Receive(ThemeAppliedMessage message)
    {
        ApplyLoanStatusForeground();
        OnPropertyChanged(nameof(LoanStatusForeground));
    }
}
