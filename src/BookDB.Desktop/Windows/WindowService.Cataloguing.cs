using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using BookDB.Desktop.Cataloguing;
using BookDB.Desktop.Import;
using BookDB.Desktop.Lookups;
using BookDB.Desktop.Shell;
using BookDB.Logic.Cataloguing;
using BookDB.Models.Entities;
using BookDB.Models.Metadata;
using Microsoft.Extensions.DependencyInjection;

namespace BookDB.Desktop.Windows;

public sealed partial class WindowService
{
    public async Task<bool?> ShowLookupWizardDialogAsync()
    {
        var viewModel = _serviceProvider.GetRequiredService<LookupWizardViewModel>();
        var dialog = new LookupWizardDialog();
        dialog.DataContext = viewModel;
        viewModel.CloseDialog = result => dialog.Close(result);
        return await dialog.ShowDialog<bool?>(GetMainWindow());
    }

    public async Task<bool?> ShowMergeReviewDialogAsync(
        IReadOnlyList<BookMetadata> sources,
        BookMetadata? currentBook,
        IReadOnlyList<CoverOption> coverOptions,
        int? existingBookId,
        int? collectionId,
        IReadOnlyList<string>? rateLimitedSources = null,
        IReadOnlyList<string>? noResultSources = null,
        IReadOnlyList<string>? erroredSources = null,
        Window? ownerWindow = null,
        int? batchQueueItemId = null)
    {
        var dialog = new MergeReviewDialog();
        var bookMetadataService = _serviceProvider.GetRequiredService<BookDB.Logic.Cataloguing.IBookMetadataService>();
        var messenger = _serviceProvider.GetRequiredService<CommunityToolkit.Mvvm.Messaging.IMessenger>();
        var viewModel = new MergeReviewViewModel(
            sources: sources,
            currentBook: currentBook,
            coverOptions: coverOptions,
            bookMetadataService: bookMetadataService,
            messenger: messenger,
            existingBookId: existingBookId,
            collectionId: collectionId,
            closeDialog: result => dialog.Close(result),
            windowService: this,
            bookService: _serviceProvider.GetRequiredService<BookDB.Logic.Books.IBookService>(),
            lookupService: _serviceProvider.GetRequiredService<BookDB.Logic.Lookups.ILookupService>(),
            rateLimitedSources: rateLimitedSources,
            noResultSources: noResultSources,
            erroredSources: erroredSources,
            batchQueueItemId: batchQueueItemId);
        await viewModel.InitializeAsync();
        dialog.DataContext = viewModel;
        var owner = ownerWindow ?? GetMainWindow();
        return await dialog.ShowDialog<bool?>(owner);
    }

    public async Task<DuplicateIsbnResult> ShowDuplicateIsbnDialogAsync(string isbn, string existingTitle)
    {
        // Both non-cancel choices write to the library, so neither sits on Enter.
        var spec = new MessageDialogSpec(
            Localization.Resources.DuplicateIsbn_Title,
            string.Format(Localization.Resources.DuplicateIsbn_Body, isbn, existingTitle),
            [
                new DialogButton(Localization.Resources.DuplicateIsbn_UpdateExisting, DuplicateIsbnResult.UpdateExisting),
                new DialogButton(Localization.Resources.DuplicateIsbn_AddCopy, DuplicateIsbnResult.AddCopy),
                new DialogButton(Localization.Resources.Common_Cancel, DuplicateIsbnResult.Cancel, IsCancel: true),
            ],
            SafeCloseResult: DuplicateIsbnResult.Cancel,
            MinWidth: 380);
        return (DuplicateIsbnResult)(await ShowMessageDialogAsync(spec, GetMainWindow()))!;
    }

    public void OpenBatchQueueWindow()
    {
        var existing = _secondaryWindows.OfType<BatchQueueWindow>().FirstOrDefault();
        if (existing is { IsVisible: true })
        {
            existing.Activate();
            return;
        }

        // If minimized (hidden), just restore
        if (existing is not null)
        {
            var mainWindowVm = _serviceProvider.GetRequiredService<MainWindowViewModel>();
            mainWindowVm.IsBatchWindowMinimized = false;
            existing.Show();
            existing.Activate();
            return;
        }

        var viewModel = _serviceProvider.GetRequiredService<BatchQueueWindowViewModel>();
        viewModel.ResetStats();
        // What the queue actually holds, so a window opened between runs still shows — and can act on —
        // anything left waiting to be reviewed.
        _ = viewModel.ShowStoredSummaryAsync();
        var window = new BatchQueueWindow { DataContext = viewModel };
        viewModel.CloseWindow = () => window.Close();

        // Wire minimize-to-status-bar
        var mainWindowViewModel = _serviceProvider.GetRequiredService<MainWindowViewModel>();
        viewModel.MinimizeWindow = () =>
        {
            mainWindowViewModel.IsBatchWindowMinimized = true;
            window.Hide();
        };

        RegisterOpenWindow(window, WindowCategory.Utility);
        window.Show(GetMainWindow());
    }

    public async Task ReviewPendingBatchItemsAsync()
    {
        // A window already open — or minimized, which keeps it registered — means the user is watching their
        // own batch: it offers Start review itself, and starting one under them would take that decision away.
        if (_secondaryWindows.OfType<BatchQueueWindow>().Any())
        {
            return;
        }

        // The queue decides, not the message: the run's count says what it routed to review, while these may
        // already have been dealt with. Asked before anything is shown, so nobody gets a window for nothing.
        var pending = await _serviceProvider.GetRequiredService<BatchQueueService>()
            .GetItemsByStatusAsync(BatchStatus.PendingReview);
        var processor = _serviceProvider.GetRequiredService<IBatchQueueProcessor>();
        if (pending.All(item => processor.IsAttended(item.BatchQueueItemId)))
        {
            return;
        }

        OpenBatchQueueWindow();
        var batchVm = GetBatchQueueWindowViewModel();
        if (batchVm is not null)
        {
            await batchVm.ReviewPendingAsync();
        }
    }

    public bool IsBatchQueueWindowOpen => _secondaryWindows.OfType<BatchQueueWindow>().Any();

    public async Task OpenNotIdentifiedWindowAsync(IReadOnlyList<int> failedItemIds)
    {
        _secondaryWindows.OfType<NotIdentifiedWindow>().FirstOrDefault()?.Close();

        var viewModel = _serviceProvider.GetRequiredService<NotIdentifiedWindowViewModel>();
        await viewModel.InitializeAsync(failedItemIds);
        var window = new NotIdentifiedWindow { DataContext = viewModel };
        viewModel.CloseWindow = () => window.Close();
        RegisterOpenWindow(window, WindowCategory.Utility);
        window.Show(GetMainWindow());
    }

    private BatchQueueWindowViewModel? GetBatchQueueWindowViewModel() =>
        _secondaryWindows.OfType<BatchQueueWindow>().FirstOrDefault()?.DataContext as BatchQueueWindowViewModel;

    public async Task StartBatchAsync(IReadOnlyList<string> isbns)
    {
        OpenBatchQueueWindow();
        var batchVm = GetBatchQueueWindowViewModel();
        if (batchVm is not null)
            await batchVm.StartBatchAsync(isbns);
    }

    public async Task StartBatchRecatalogAsync(IReadOnlyList<int> bookIds)
    {
        OpenBatchQueueWindow();
        var batchVm = GetBatchQueueWindowViewModel();
        if (batchVm is not null)
            await batchVm.StartRecatalogAsync(bookIds);
    }

    public async Task StartBatchRecatalogAsync(int bookId, string isbn)
    {
        OpenBatchQueueWindow();
        var batchVm = GetBatchQueueWindowViewModel();
        if (batchVm is not null)
            await batchVm.StartRecatalogAsync(bookId, isbn);
    }

    public async Task<bool?> ShowImportWizardAsync(string? initialPath = null)
    {
        var viewModel = _serviceProvider.GetRequiredService<ImportWizardViewModel>();
        await viewModel.InitializeAsync();
        if (!string.IsNullOrEmpty(initialPath))
            viewModel.Step1.FilePath = initialPath;

        var window = new ImportWizardWindow();
        window.DataContext = viewModel;
        viewModel.CloseDialog = result => window.Close(result);
        return await window.ShowDialog<bool?>(GetMainWindow());
    }

    public async Task ShowReaderwareDbImportDialogAsync()
    {
        var viewModel = _serviceProvider.GetRequiredService<ReaderwareDbImportViewModel>();
        await viewModel.InitializeAsync();

        var dialog = new ReaderwareDbImportDialog { DataContext = viewModel };
        viewModel.CloseDialog = result => dialog.Close(result);
        var outputDir = await dialog.ShowDialog<string?>(GetMainWindow());

        // On success the dialog returns the converted backup folder — hand it to the Import Wizard.
        if (!string.IsNullOrEmpty(outputDir))
            await ShowImportWizardAsync(outputDir);
    }

    public async Task ShowManageLookupsAsync(string? initialTab = null)
    {
        var existing = _secondaryWindows.OfType<ManageLookupsWindow>().FirstOrDefault();
        if (existing is { IsVisible: true })
        {
            existing.Activate();
            return;
        }

        var viewModel = _serviceProvider.GetRequiredService<ManageLookupsViewModel>();
        await viewModel.InitializeAsync(initialTab);
        var win = new ManageLookupsWindow { DataContext = viewModel };
        viewModel.CloseWindow = () => win.Close();
        RegisterOpenWindow(win, WindowCategory.Utility);
        win.Show(GetMainWindow());
    }

    public async Task<IReadOnlyList<string>?> ShowCsvColumnPickerAsync(
        IReadOnlyList<string> allColumns,
        IReadOnlyList<string> defaultSelected)
    {
        var viewModel = _serviceProvider.GetRequiredService<CsvColumnPickerViewModel>();
        viewModel.Initialize(allColumns, defaultSelected);
        var dialog = new CsvColumnPickerDialog { DataContext = viewModel };
        viewModel.CloseDialog = result => dialog.Close(result);
        return await dialog.ShowDialog<IReadOnlyList<string>?>(GetMainWindow());
    }

    public async Task<int?> ShowMergeTargetPickerAsync(
        string sourceName,
        int sourceId,
        IReadOnlyList<LookupEntryRow> candidates,
        Window? owner = null)
    {
        var viewModel = _serviceProvider.GetRequiredService<MergeTargetPickerViewModel>();
        viewModel.Initialize(sourceName, candidates, sourceId);
        var dialog = new MergeTargetPickerDialog { DataContext = viewModel };
        viewModel.CloseDialog = result => dialog.Close(result);
        var effectiveOwner = owner ?? _secondaryWindows.LastOrDefault(w => w.IsActive) ?? GetMainWindow();
        return await dialog.ShowDialog<int?>(effectiveOwner);
    }
}
