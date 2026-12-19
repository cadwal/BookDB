using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Threading;
using BookDB.Desktop.Books;
using BookDB.Desktop.Messages;
using BookDB.Desktop.Windows;
using BookDB.Desktop.UpdateCheck;
using BookDB.Data.Interfaces;
using BookDB.Desktop.Companion;
using BookDB.Desktop.Library;
using BookDB.Help;
using BookDB.Logic.Cataloguing;
using BookDB.Logic.Library;
using BookDB.Logic.Lookups;
using BookDB.Logic.Output;
using BookDB.Models.Configuration;
using BookDB.Models;
using BookDB.Models.Interfaces;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Serilog;

namespace BookDB.Desktop.Shell;

public partial class MainWindowViewModel : ObservableObject
{
    private readonly ILookupService _lookupService;
    private readonly IWindowService _windowService;
    private readonly IFilePickerService _filePickerService;
    private readonly ICsvExportService _csvExportService;
    private readonly ISettingsService _settingsService;
    private readonly IConnectionHealthMonitor _connectionMonitor;
    private readonly IConnectionFailureClassifier _connectionClassifier;
    private readonly IBootstrapConfigService _bootstrapConfig;
    private readonly AppSettings _appSettings;
    private readonly IReleaseNotesService _releaseNotesService;
    private readonly IUpdateCheckService _updateCheckService;
    private readonly ICompanionStatusReporter _companionStatus;
    private readonly LibraryBackupCoordinator _backupCoordinator;

    private const string LastSeenReleaseNotesVersionKey = "ReleaseNotes.LastSeenVersion";

    // Set by the weekly update check when a newer version is available; consumed by the status-bar hint.
    private InstallChannel _updateChannel;
    private string _latestVersionText = string.Empty;
    private string _currentVersionText = string.Empty;

    [ObservableProperty]
    private bool _showUpdateAvailable;

    public string UpdateAvailableText => Localization.Resources.StatusBar_UpdateAvailable;

    public FilterPanelViewModel FilterPanel { get; }
    public BookListViewModel BookList { get; }
    public BookDetailViewModel BookDetail { get; }
    public CollectionSelectorViewModel CollectionSelector { get; }

    [ObservableProperty]
    private string _bookCountText = string.Empty;

    [ObservableProperty]
    private string _batchQueueStatusText = string.Empty;

    [ObservableProperty]
    private bool _isBatchQueueRunning;

    /// <summary>
    /// True when the BatchQueueWindow has been minimized to the status bar via the Minimize button.
    /// The status bar shows a clickable indicator; clicking it calls ReopenBatchWindowCommand.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowBatchStatusBar))]
    private bool _isBatchWindowMinimized;

    /// <summary>
    /// True when the batch queue is either running or minimized — shows the status bar section.
    /// </summary>
    public bool ShowBatchStatusBar => IsBatchQueueRunning || IsBatchWindowMinimized;

    /// <summary>
    /// The status bar's word on the books that runs nobody watched could not identify, kept until the user opens
    /// it; null and hidden otherwise. A notice, not a window, because the user is likely at the shelf with the phone.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowNotIdentifiedNotice))]
    private string? _notIdentifiedText;

    public bool ShowNotIdentifiedNotice => NotIdentifiedText is not null;

    private IReadOnlyList<int> _notIdentifiedItemIds = [];

    /// <summary>Status-bar indicator for a mid-session connection loss; empty and hidden while healthy.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowConnectionStatus))]
    private string _connectionStatusText = string.Empty;

    // Drive the status-bar pill's appearance: amber + pulsing while retrying, red + steady once lost.
    [ObservableProperty]
    private bool _isConnectionDegraded;

    [ObservableProperty]
    private bool _isConnectionLost;

    public bool ShowConnectionStatus => !string.IsNullOrEmpty(ConnectionStatusText);

    // Status-bar companion indicator. The companion is a listener with no window, so the status bar is the
    // only place its state is visible while working; a row in Settings is somewhere you have to go and look.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowCompanionStatus))]
    [NotifyPropertyChangedFor(nameof(CompanionStatusText))]
    private bool _isCompanionRunning;

    /// <summary>Enabled but unable to take its port — worth showing precisely because it looks like "on".</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowCompanionStatus))]
    [NotifyPropertyChangedFor(nameof(CompanionStatusText))]
    private bool _isCompanionFailed;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CompanionDeviceText))]
    private int _companionDeviceCount;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CompanionStatusText))]
    private string _companionPort = string.Empty;

    /// <summary>A companion nobody has turned on is not news, so the indicator is absent rather than off.</summary>
    public bool ShowCompanionStatus => IsCompanionRunning || IsCompanionFailed;

    public string CompanionStatusText => IsCompanionFailed
        ? Localization.Resources.StatusBar_Companion_Failed
        : string.Format(
            System.Globalization.CultureInfo.CurrentCulture,
            Localization.Resources.StatusBar_Companion_Running,
            CompanionPort);

    /// <summary>Zero is worth showing: a running companion with nothing paired is the state a first phone
    /// has to be walked through, and the number is how you tell that from a device that has gone missing.</summary>
    public string CompanionDeviceText => string.Format(
        System.Globalization.CultureInfo.CurrentCulture,
        Localization.Resources.StatusBar_Companion_Devices,
        CompanionDeviceCount);

    // Status-bar storage-kind indicator (fixed for the app's lifetime — changing backend restarts the app).
    // The popup shows connection facts from the bootstrap config; credentials never appear.
    public bool IsRemoteStorage { get; }
    public string StorageBackendName { get; } = string.Empty;
    public string StorageLocationLabel { get; } = string.Empty;
    public string StorageLocationValue { get; } = string.Empty;
    public string StorageDatabaseName { get; } = string.Empty;
    public string StorageUserName { get; } = string.Empty;

    /// <summary>Popup connection-state row for a remote backend; mirrors the health monitor.</summary>
    [ObservableProperty]
    private string _storageConnectionStateText = string.Empty;

    private void UpdateConnectionStatus()
    {
        var state = _connectionMonitor.State;
        IsConnectionDegraded = state == ConnectionHealth.Degraded;
        IsConnectionLost = state == ConnectionHealth.Lost;
        ConnectionStatusText = state switch
        {
            ConnectionHealth.Degraded => Localization.Resources.StatusBar_Connection_Reconnecting,
            ConnectionHealth.Lost => Localization.Resources.StatusBar_Connection_Lost,
            _ => string.Empty,
        };
        StorageConnectionStateText = state switch
        {
            ConnectionHealth.Degraded => Localization.Resources.StatusBar_Connection_Reconnecting,
            ConnectionHealth.Lost => Localization.Resources.StatusBar_Connection_Lost,
            _ => Localization.Resources.StatusBar_Storage_State_Connected,
        };
    }

    private void UpdateCompanionStatus()
    {
        // Never null in production; substituted test doubles answer null, as with the bootstrap config above.
        var status = _companionStatus.Status ?? CompanionHostStatus.Stopped;
        IsCompanionRunning = status.State == CompanionHostState.Running;
        IsCompanionFailed = status.State == CompanionHostState.Failed;
        CompanionDeviceCount = _companionStatus.PairedDeviceCount;
        CompanionPort = status.Endpoint ?? string.Empty;
    }

    private async Task HandleConnectionEscalationAsync()
    {
        if (await _windowService.ShowConnectionLostEscalationDialogAsync())
            Exit();
    }

    // A read-heavy operation (backup, export, print) that fails on a dropped remote connection drives the
    // shared status-bar indicator; the monitor then retries in the background. Returns true when the failure
    // was a connection loss so the caller can skip its generic error dialog.
    private bool ReportIfConnectionLoss(Exception ex) =>
        _connectionMonitor.ReportIfConnectionLoss(_connectionClassifier, ex);

    [ObservableProperty]
    private double _filterPanelWidth = 200.0;

    [ObservableProperty]
    private double _detailPanelWidth = 400.0;

    [ObservableProperty]
    private bool _detailPanelVisible = true;

    [ObservableProperty]
    private double _windowWidth = 1200.0;

    [ObservableProperty]
    private double _windowHeight = 800.0;

    [ObservableProperty]
    private double _windowLeft = double.NaN;

    [ObservableProperty]
    private double _windowTop = double.NaN;

    public string DetailPanelToggleChevron => DetailPanelVisible ? "\u00AB" : "\u00BB";

    partial void OnDetailPanelVisibleChanged(bool value)
    {
        OnPropertyChanged(nameof(DetailPanelToggleChevron));
    }

    // Disabled placeholder shown when no secondary windows are open; instance-level so its localized
    // label reflects the culture active when the window is built.
    private readonly OpenWindowEntry _noWindowsSentinel =
        new(Localization.Resources.Menu_Window_NoOpenWindows, new RelayCommand(() => { }, () => false));

    private static readonly OpenWindowEntry _categorySeparator = OpenWindowEntry.CreateSeparator();

    /// <summary>
    /// The currently open secondary windows shown in the _Window menu, grouped BookEdit-then-Utility with a
    /// single separator between the groups. WindowService calls AddOpenWindow/RemoveOpenWindow to keep this
    /// up to date; the sentinel entry is shown when no secondary windows are open.
    /// </summary>
    public ObservableCollection<OpenWindowEntry> OpenWindowEntries { get; } = [];

    public void AddOpenWindow(OpenWindowEntry entry)
    {
        var windows = LiveWindowEntries();
        windows.Add(entry);
        RebuildWindowMenu(windows);
    }

    public void RemoveOpenWindow(OpenWindowEntry entry)
    {
        var windows = LiveWindowEntries();
        windows.Remove(entry);
        RebuildWindowMenu(windows);
    }

    // The real window entries currently listed, in order, without the sentinel/separator chrome.
    private List<OpenWindowEntry> LiveWindowEntries() =>
        OpenWindowEntries.Where(e => !e.IsSeparator && !ReferenceEquals(e, _noWindowsSentinel)).ToList();

    // Rebuilds the menu so BookEdit windows always precede Utility windows with a single separator between
    // the two groups, independent of the order windows opened and closed in. Within-group order is preserved.
    private void RebuildWindowMenu(List<OpenWindowEntry> windows)
    {
        OpenWindowEntries.Clear();
        if (windows.Count == 0)
        {
            OpenWindowEntries.Add(_noWindowsSentinel);
            return;
        }

        var bookEdit = windows.Where(e => e.Category == WindowCategory.BookEdit).ToList();
        var utility = windows.Where(e => e.Category == WindowCategory.Utility).ToList();
        foreach (var e in bookEdit)
            OpenWindowEntries.Add(e);
        if (bookEdit.Count > 0 && utility.Count > 0)
            OpenWindowEntries.Add(_categorySeparator);
        foreach (var e in utility)
            OpenWindowEntries.Add(e);
    }

    public MainWindowViewModel(
        FilterPanelViewModel filterPanel,
        BookListViewModel bookList,
        BookDetailViewModel bookDetail,
        CollectionSelectorViewModel collectionSelector,
        ILookupService lookupService,
        IWindowService windowService,
        IMessenger messenger,
        IFilePickerService filePickerService,
        ICsvExportService csvExportService,
        ISettingsService settingsService,
        IConnectionHealthMonitor connectionMonitor,
        IConnectionFailureClassifier connectionClassifier,
        IBootstrapConfigService bootstrapConfig,
        AppSettings appSettings,
        IReleaseNotesService releaseNotesService,
        IUpdateCheckService updateCheckService,
        ICompanionStatusReporter companionStatus,
        LibraryBackupCoordinator backupCoordinator)
    {
        OpenWindowEntries.Add(_noWindowsSentinel);
        FilterPanel = filterPanel;
        BookList = bookList;
        BookDetail = bookDetail;
        CollectionSelector = collectionSelector;
        _lookupService = lookupService;
        _windowService = windowService;
        _filePickerService = filePickerService;
        _csvExportService = csvExportService;
        _settingsService = settingsService;
        _connectionMonitor = connectionMonitor;
        _connectionClassifier = connectionClassifier;
        _bootstrapConfig = bootstrapConfig;
        _appSettings = appSettings;
        _releaseNotesService = releaseNotesService;
        _updateCheckService = updateCheckService;
        _companionStatus = companionStatus;
        _backupCoordinator = backupCoordinator;

        IsRemoteStorage = _appSettings.Backend.IsRemote();
        // Load() never returns null in production; substituted test doubles may, so fall back to defaults.
        var storageConfig = _bootstrapConfig.Load() ?? new BootstrapConfig();
        switch (_appSettings.Backend)
        {
            case DatabaseBackend.PostgreSql:
                StorageBackendName = Localization.Resources.Settings_Database_Backend_Postgres;
                StorageLocationLabel = Localization.Resources.StatusBar_Storage_Host_Label;
                StorageLocationValue = $"{storageConfig.Postgres.Host}:{storageConfig.Postgres.Port}";
                StorageDatabaseName = storageConfig.Postgres.Database;
                StorageUserName = storageConfig.Postgres.Username;
                break;
            case DatabaseBackend.MySql:
                StorageBackendName = Localization.Resources.Settings_Database_Backend_MySql;
                StorageLocationLabel = Localization.Resources.StatusBar_Storage_Host_Label;
                StorageLocationValue = $"{storageConfig.MySql.Host}:{storageConfig.MySql.Port}";
                StorageDatabaseName = storageConfig.MySql.Database;
                StorageUserName = storageConfig.MySql.Username;
                break;
            default:
                StorageBackendName = Localization.Resources.Settings_Database_Backend_Sqlite;
                StorageLocationLabel = Localization.Resources.StatusBar_Storage_File_Label;
                StorageLocationValue = _appSettings.SqliteLibraryPath ?? string.Empty;
                break;
        }
        UpdateConnectionStatus();
        UpdateCompanionStatus();

        // Raised from whatever thread started the host or paired a device, which is not the UI one.
        _companionStatus.StatusChanged += (_, _) => Dispatcher.UIThread.Post(UpdateCompanionStatus);

        _connectionMonitor.StateChanged += (_, _) => Dispatcher.UIThread.Post(UpdateConnectionStatus);
        _connectionMonitor.Reconnected += (_, _) => Dispatcher.UIThread.Post(() => _ = BookList.LoadBooksAsync());
        _connectionMonitor.Escalated += (_, _) => Dispatcher.UIThread.Post(() => _ = HandleConnectionEscalationAsync());

        messenger.Register<BookCountChangedMessage>(this, (r, m) =>
        {
            var (filteredTotal, grandTotal) = m.Value;
            ((MainWindowViewModel)r).UpdateBookCountText(filteredTotal, grandTotal);
        });

        messenger.Register<BatchQueueProgressMessage>(this, (_, msg) =>
        {
            IsBatchQueueRunning = msg.IsRunning;
            BatchQueueStatusText = ComposeBatchStatusText(
                msg.IsRunning, IsBatchWindowMinimized, msg.Current, msg.Total,
                msg.ToReviewCount, msg.FailedCount);
            OnPropertyChanged(nameof(ShowBatchStatusBar));

            // A run that ends with reviews waiting and no window watching it came from somewhere with no
            // screen of its own — a phone. Posted, because a window has to be opened on the UI thread and
            // the processor's progress arrives on its own.
            if (!msg.IsRunning && msg.ToReviewCount > 0)
            {
                Dispatcher.UIThread.Post(() => _ = _windowService.ReviewPendingBatchItemsAsync());
            }

            if (!msg.IsRunning && msg.FailedItemIds.Count > 0)
                Dispatcher.UIThread.Post(() => RaiseNotIdentifiedNotice(msg.FailedItemIds));

            // The batch window reloads the list for a run it watches; an unwatched run, the phone's, has to ask
            // for it here, or its books stay out of the list until something else reloads it.
            if (!msg.IsRunning && msg.Total > 0)
            {
                Dispatcher.UIThread.Post(() =>
                {
                    if (!_windowService.IsBatchQueueWindowOpen)
                        messenger.Send(new BookSavedMessage(0));
                });
            }
        });

        // Collections were added/renamed/deleted/reordered in Manage Lookups — refresh the selector.
        messenger.Register<CollectionsChangedMessage>(this, (r, m) =>
            _ = ((MainWindowViewModel)r).ReloadCollectionsAsync(m));
        // Update ShowBatchStatusBar whenever IsBatchWindowMinimized changes
        PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(IsBatchWindowMinimized))
                OnPropertyChanged(nameof(ShowBatchStatusBar));
        };
    }

    /// <summary>
    /// Status-bar batch text: progress while running (or the completion header once minimized),
    /// plus the running outcome — items routed to review and failures — so a batch can be
    /// followed and judged without opening its window. Outcome parts appear only when non-zero.
    /// </summary>
    internal static string ComposeBatchStatusText(
        bool isRunning, bool isMinimized, int current, int total, int toReview, int failed)
    {
        string baseText;
        if (isRunning)
            baseText = string.Format(Localization.Resources.StatusBar_BatchQueue_Progress, current, total);
        else if (isMinimized)
            baseText = Localization.Resources.BatchQueue_CompleteHeader;
        else
            return string.Empty;

        var toReviewText = toReview > 0
            ? string.Format(Localization.Resources.StatusBar_BatchQueue_ToReview, toReview)
            : null;
        var failedText = failed > 0
            ? string.Format(Localization.CountedText.Pick(failed, Localization.Resources.StatusBar_BatchQueue_Failed_One, Localization.Resources.StatusBar_BatchQueue_Failed_Other), failed)
            : null;

        var outcome = (toReviewText, failedText) switch
        {
            (null, null) => null,
            ({ } review, null) => review,
            (null, { } fail) => fail,
            ({ } review, { } fail) => string.Format(
                Localization.Resources.StatusBar_BatchQueue_OutcomePair, review, fail)
        };

        return outcome is null
            ? baseText
            : string.Format(Localization.Resources.StatusBar_BatchQueue_WithOutcome, baseText, outcome);
    }

    private void UpdateBookCountText(int filteredTotal, int grandTotal)
        => BookCountText = ComposeBookCountText(filteredTotal, grandTotal);

    internal static string ComposeBookCountText(int filteredTotal, int grandTotal)
    {
        if (filteredTotal == 0 && grandTotal == 0)
            return string.Empty;

        // The noun follows the shown count, so the filtered count picks the form when a filter is active.
        return filteredTotal == grandTotal
            ? string.Format(
                Localization.CountedText.Pick(grandTotal, Localization.Resources.StatusBar_BookCount_All_One, Localization.Resources.StatusBar_BookCount_All_Other),
                grandTotal)
            : string.Format(
                Localization.CountedText.Pick(filteredTotal, Localization.Resources.StatusBar_BookCount_Filtered_One, Localization.Resources.StatusBar_BookCount_Filtered_Other),
                filteredTotal, grandTotal);
    }

    // Reloads collections into the selector after they change in Manage Lookups, preserving the
    // current selection where possible (falls back to selecting all if nothing remains selected). A collection merged
    // away hands its place in the selection to the one kept, so its books stay in the list.
    private async Task ReloadCollectionsAsync(CollectionsChangedMessage change)
    {
        try
        {
            var collections = await _lookupService.GetCollectionsAsync();
            var existingIds = collections.Select(c => c.CollectionId).ToHashSet();
            // The Uncategorized sentinel is a valid selection even though it is not a real collection id.
            var selectedIds = CollectionSelector.CollectionItems
                .Where(i => i.IsSelected && (existingIds.Contains(i.Id) || i.Id == CollectionFilter.Uncategorized))
                .Select(i => i.Id)
                .ToHashSet();
            if (change.Merged is { } merge && existingIds.Contains(merge.TargetId)
                && CollectionSelector.CollectionItems.Any(i => i.IsSelected && i.Id == merge.SourceId))
                selectedIds.Add(merge.TargetId);
            if (change.AddedForImport is { } added && existingIds.Contains(added))
                selectedIds.Add(added);
            if (selectedIds.Count == 0)
                selectedIds = existingIds.Append(CollectionFilter.Uncategorized).ToHashSet();
            CollectionSelector.Initialize(collections, selectedIds);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "MainWindowViewModel: reloading collections failed");
        }
    }

    /// <summary>False until the library is loaded into the window, as when its server cannot be reached at startup.</summary>
    public bool LibraryOpened { get; private set; }

    private bool _settingsLoaded;

    public async Task InitializeAsync(CancellationToken ct = default)
    {
        LibraryOpened = true;
        try
        {
            FilterPanelWidth = await LoadDoubleSettingAsync("FilterPanelWidth", FilterPanelWidth, ct);
            DetailPanelWidth = await LoadDoubleSettingAsync("DetailPanelWidth", DetailPanelWidth, ct);

            var detailVisibleStr = await _settingsService.GetAsync("DetailPanelVisible", ct);
            if (detailVisibleStr != null && bool.TryParse(detailVisibleStr, out var dv))
                DetailPanelVisible = dv;

            WindowWidth = await LoadDoubleSettingAsync("WindowWidth", WindowWidth, ct, min: 400);
            WindowHeight = await LoadDoubleSettingAsync("WindowHeight", WindowHeight, ct, min: 300);
            WindowLeft = await LoadDoubleSettingAsync("WindowLeft", WindowLeft, ct);
            WindowTop = await LoadDoubleSettingAsync("WindowTop", WindowTop, ct);

            var collections = await _lookupService.GetCollectionsAsync(ct);

            var selectedIdsStr = await _settingsService.GetAsync(SelectedCollectionsSetting.Key, ct);
            System.Collections.Generic.HashSet<int> selectedIds;
            if (selectedIdsStr != null)
            {
                selectedIds = SelectedCollectionsSetting.Parse(selectedIdsStr);
            }
            else
            {
                // First run: all collections selected, plus Uncategorized so any orphaned books stay visible.
                selectedIds = collections.Select(c => c.CollectionId)
                    .Append(CollectionFilter.Uncategorized)
                    .ToHashSet();
            }

            // One-time upgrade: a selection persisted before the Uncategorized filter existed has no sentinel,
            // so orphaned books would be hidden. Seed it selected exactly once; after that the user's own
            // choice (including deselecting it) is respected because the flag is set.
            var seeded = await _settingsService.GetAsync("UncategorizedFilterSeeded", ct);
            if (!bool.TryParse(seeded, out var wasSeeded) || !wasSeeded)
            {
                selectedIds.Add(CollectionFilter.Uncategorized);
                await _settingsService.SetAsync("UncategorizedFilterSeeded", "true", ct);
            }

            CollectionSelector.Initialize(collections, selectedIds);

            await BookList.InitializeAsync(ct);
            _settingsLoaded = true;
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Failed to load settings from database; proceeding with defaults");
        }
    }

    [RelayCommand]
    private void ReopenBatchWindow()
    {
        _windowService.OpenBatchQueueWindow();
    }

    /// <summary>
    /// A watched run's window already lists its failures, so only an unwatched run raises the notice. It adds to
    /// what the notice holds: the phone's books arrive one by one, and the queue goes idle between them, so one
    /// batch from the phone can end as several runs.
    /// </summary>
    private void RaiseNotIdentifiedNotice(IReadOnlyList<int> failedItemIds)
    {
        if (_windowService.IsBatchQueueWindowOpen)
            return;

        ShowNotIdentifiedItems([.. _notIdentifiedItemIds.Union(failedItemIds)]);
    }

    private void ShowNotIdentifiedItems(IReadOnlyList<int> itemIds)
    {
        _notIdentifiedItemIds = itemIds;
        NotIdentifiedText = itemIds.Count == 0 ? null : string.Format(
            Localization.CountedText.Pick(
                _notIdentifiedItemIds.Count,
                Localization.Resources.StatusBar_NotIdentified_One,
                Localization.Resources.StatusBar_NotIdentified_Other),
            _notIdentifiedItemIds.Count);
    }

    [RelayCommand]
    private async Task ShowNotIdentifiedAsync()
    {
        var listed = _notIdentifiedItemIds;
        await _windowService.OpenNotIdentifiedWindowAsync(listed);
        // Only what the window lists: a run may have ended while it opened.
        ShowNotIdentifiedItems([.. _notIdentifiedItemIds.Except(listed)]);
    }

    [RelayCommand]
    private async Task CatalogByIsbnAsync()
    {
        try
        {
            await _windowService.ShowLookupWizardDialogAsync();
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Failed to open Catalog by ISBN wizard");
        }
    }

    [RelayCommand]
    private async Task ShowAboutAsync()
    {
        try
        {
            await _windowService.ShowAboutAsync();
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Failed to show About dialog");
        }
    }

    /// <summary>
    /// First main-window open after an update: offers the "what's new" notes once per version.
    /// Yes and Skip both record the version as seen; Esc/X/Cancel defers to the next start. A fresh
    /// install seeds the version silently, and a version without notes never prompts.
    /// </summary>
    [RelayCommand]
    private async Task OfferReleaseNotesAsync()
    {
        try
        {
            var current = _releaseNotesService.CurrentVersion;
            var lastSeen = await _settingsService.GetAsync(LastSeenReleaseNotesVersionKey);
            if (lastSeen == current) return;
            if (string.IsNullOrEmpty(lastSeen))
            {
                await _settingsService.SetAsync(LastSeenReleaseNotesVersionKey, current);
                return;
            }

            var notes = _releaseNotesService.GetNotes(current);
            if (notes is null) return;

            var choice = await _windowService.ShowReleaseNotesPromptAsync(current);
            if (choice == ReleaseNotesChoice.Defer) return;

            await _settingsService.SetAsync(LastSeenReleaseNotesVersionKey, current);
            if (choice == ReleaseNotesChoice.Show)
                await _windowService.ShowReleaseNotesAsync(current, notes);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Failed to offer release notes");
        }
    }

    [RelayCommand]
    private async Task CheckForUpdatesAsync()
    {
        try
        {
            var status = await _updateCheckService.CheckAsync();
            if (status.IsUpdateAvailable && status.Latest is { } latest)
            {
                _updateChannel = status.Channel;
                _latestVersionText = latest.ToString();
                _currentVersionText = status.Current.ToString();
                ShowUpdateAvailable = true;
            }
            else
            {
                // Cleared immediately once the running version has caught up — no manual dismiss.
                ShowUpdateAvailable = false;
            }
        }
        catch (Exception ex)
        {
            // A failed update check never surfaces to the user.
            Log.Error(ex, "Update check failed");
        }
    }

    [RelayCommand]
    private async Task OpenUpdateHintAsync()
    {
        if (!ShowUpdateAvailable) return;
        await _windowService.ShowUpdateHintAsync(_updateChannel, _latestVersionText, _currentVersionText);
    }

    [RelayCommand]
    private void RecatalogSelected() => BookList.RecatalogSelectedCommand.Execute(null);


    [RelayCommand]
    private async Task RecatalogAll()
    {
        try
        {
            var bookCount = BookList.FilteredTotal;
            if (bookCount == 0) return;

            // Re-cataloguing deletes nothing, so it asks with a plain confirmation: the delete dialog put a
            // red "Delete" against "Keep book" on an action that only looks metadata up again.
            var confirmed = await _windowService.ShowConfirmAsync(
                Localization.Resources.RecatalogAll_ConfirmTitle,
                string.Format(Localization.CountedText.Pick(bookCount, Localization.Resources.RecatalogAll_Confirm_One, Localization.Resources.RecatalogAll_Confirm_Other), bookCount));
            if (confirmed != true) return;

            await BookList.RecatalogAllAsync();
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Failed to start re-catalog for all books");
        }
    }

    [RelayCommand]
    private async Task ImportFromReaderware()
    {
        await _windowService.ShowImportWizardAsync();
    }

    [RelayCommand]
    private async Task ImportFromReaderwareDatabase()
    {
        await _windowService.ShowReaderwareDbImportDialogAsync();
    }

    [RelayCommand]
    private async Task OpenManageLookupsAsync()
    {
        await _windowService.ShowManageLookupsAsync();
    }

    [RelayCommand]
    private async Task OpenManageBorrowersAsync()
    {
        await _windowService.ShowManageBorrowersAsync();
    }

    [RelayCommand]
    private async Task OpenSettingsAsync()
    {
        try
        {
            await _windowService.ShowSettingsAsync();
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Failed to open Settings");
        }
    }

    [RelayCommand]
    private async Task OpenStatistics()
    {
        await _windowService.OpenStatisticsWindowAsync();
    }

    [RelayCommand]
    private async Task OpenMaintenanceAsync()
    {
        try
        {
            await _windowService.ShowMaintenanceDialogAsync();
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Failed to open Maintenance");
        }
    }

    [RelayCommand]
    private void OpenHelpGettingStarted() =>
        _windowService.OpenHelpWindow(HelpTab.GettingStarted);

    [RelayCommand]
    private void OpenHelpKeyboardShortcuts() =>
        _windowService.OpenHelpWindow(HelpTab.KeyboardShortcuts);

    [RelayCommand]
    private void OpenHelpFieldGlossary() =>
        _windowService.OpenHelpWindow(HelpTab.FieldGlossary);

    [RelayCommand]
    private void OpenHelpImportGuide() =>
        _windowService.OpenHelpWindow(HelpTab.ImportGuide);

    [RelayCommand]
    private void OpenHelpDataSources() =>
        _windowService.OpenHelpWindow(HelpTab.DataSources);

    [RelayCommand]
    private void OpenHelpRemoteDatabases() =>
        _windowService.OpenHelpWindow(HelpTab.RemoteDatabases);

    [RelayCommand]
    private Task BackupAsync() => _backupCoordinator.BackupAsync();

    [RelayCommand]
    private Task RestoreAsync() => _backupCoordinator.RestoreAsync();

    [RelayCommand]
    private async Task ExportCsvAsync()
    {
        try
        {
            var selectedColumns = await _windowService.ShowCsvColumnPickerAsync(
                _csvExportService.AllColumnNames,
                _csvExportService.DefaultColumnNames);
            if (selectedColumns == null)
                return;

            var outputPath = await _filePickerService.SaveFileAsync(Localization.Resources.FilePicker_ExportBooks, "books-export.csv", [".csv"]);
            if (string.IsNullOrEmpty(outputPath))
                return;

            var progress = _windowService.ShowProgressWindow(Localization.Resources.Export_Header);
            try
            {
                await _csvExportService.ExportAsync(new BookDB.Logic.Output.CsvExportParameters(
                    OutputPath: outputPath,
                    SelectedColumns: selectedColumns,
                    CollectionIds: BookList.ActiveCollectionIds,
                    SearchBookIds: BookList.ActiveSearchBookIds,
                    FacetFilters: BookList.ActiveFacetFilters,
                    SortColumn: BookList.SortColumn,
                    SortAscending: BookList.SortAscending),
                    progress: CsvExportProgressLocalizer.Localizing(progress));
            }
            finally { progress.Close(); }
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Export CSV failed");
            ReportIfConnectionLoss(ex);
        }
    }

    [RelayCommand]
    private async Task PrintListAsync()
    {
        try
        {
            var parameters = await _windowService.ShowPrintDialogAsync(
                collectionIds: BookList.ActiveCollectionIds,
                searchBookIds: BookList.ActiveSearchBookIds,
                facetFilters: BookList.ActiveFacetFilters,
                sortColumn: BookList.SortColumn,
                sortAscending: BookList.SortAscending,
                bookCount: BookList.FilteredTotal);

            // null means user cancelled — PrintDialogViewModel already called GenerateAsync
            // and opened the viewer before returning non-null parameters.
            if (parameters == null)
                return;
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Print list failed");
            if (!ReportIfConnectionLoss(ex))
                _ = _windowService.ShowInfoAsync(string.Format(Localization.Resources.PrintList_Failed, ex.Message));
        }
    }

    [RelayCommand]
    private void Exit()
    {
        // TryShutdown (not Shutdown) so the main window's close guard can veto — a forced
        // shutdown would silently drop unsaved edits.
        if (Avalonia.Application.Current?.ApplicationLifetime is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime desktop)
            desktop.TryShutdown();
    }

    /// <summary>
    /// The aggregate shutdown confirmation: batch warning, then the inline editor's
    /// unsaved-changes prompt, then every guarded secondary window's own confirmation.
    /// Returns false if any guard refuses. On true, all secondary windows are already
    /// closed — the caller only has to complete the main window's close.
    /// </summary>
    public async Task<bool> ConfirmShutdownAsync()
    {
        if (!await ConfirmOpenWorkAsync(_windowService.ShowMainShutdownWarningAsync)) return false;

        // Close the satellites before the main close completes: the app exits with the main
        // window (ShutdownMode.OnMainWindowClose), so anything still open would be torn down.
        _windowService.CloseAllSecondaryWindows();
        return true;
    }

    /// <summary>
    /// The same confirmations before a restart, a library move or a restore, which the main window outlives for a
    /// while: an edit the user discards is gone from the panel, so nothing asks about it again.
    /// </summary>
    public async Task<bool> ConfirmOpenWorkAsync()
    {
        if (!await ConfirmOpenWorkAsync(_windowService.ShowBatchStopWarningAsync)) return false;
        if (BookDetail.HasUnsavedChanges)
            await BookDetail.DiscardEditAsync();
        return true;
    }

    private async Task<bool> ConfirmOpenWorkAsync(Func<Task<bool?>> warnAboutBatch)
    {
        if (IsBatchQueueRunning && await warnAboutBatch() != true) return false;
        return await BookDetail.TryNavigateAwayAsync() && await _windowService.ConfirmCloseGuardedWindowsAsync();
    }

    public async Task PersistSettingsAsync(CancellationToken ct = default)
    {
        // The window then holds the defaults, which would replace what the library has saved.
        if (!_settingsLoaded)
            return;

        await _settingsService.SetAsync("FilterPanelWidth", FilterPanelWidth.ToString(CultureInfo.InvariantCulture), ct);
        await _settingsService.SetAsync("DetailPanelWidth", DetailPanelWidth.ToString(CultureInfo.InvariantCulture), ct);
        await _settingsService.SetAsync("DetailPanelVisible", DetailPanelVisible.ToString(), ct);
        await _settingsService.SetAsync("WindowWidth", WindowWidth.ToString(CultureInfo.InvariantCulture), ct);
        await _settingsService.SetAsync("WindowHeight", WindowHeight.ToString(CultureInfo.InvariantCulture), ct);
        await _settingsService.SetAsync("WindowLeft", WindowLeft.ToString(CultureInfo.InvariantCulture), ct);
        await _settingsService.SetAsync("WindowTop", WindowTop.ToString(CultureInfo.InvariantCulture), ct);

        await BookList.PersistColumnStateAsync(ct);

        var selectedIds = SelectedCollectionsSetting.Format(
            CollectionSelector.CollectionItems
                .Where(c => c.IsSelected)
                .Select(c => c.Id));
        await _settingsService.SetAsync(SelectedCollectionsSetting.Key, selectedIds, ct);
    }
    
    private async Task<double> LoadDoubleSettingAsync(string key, double fallback, CancellationToken ct, double min = double.NegativeInfinity)
    {
        var str = await _settingsService.GetAsync(key, ct);
        if (str != null && double.TryParse(str, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && value >= min)
            return value;
        return fallback;
    }
}
