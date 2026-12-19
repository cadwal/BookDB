using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Threading;
using BookDB.Desktop.Localization;
using BookDB.Desktop.Messages;
using BookDB.Desktop.Windows;
using BookDB.Logic.Import;
using BookDB.Logic.Lookups;
using BookDB.Models.Interfaces;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Serilog;

namespace BookDB.Desktop.Import;

/// <summary>
/// Wizard shell ViewModel — owns step navigation and delegates to per-step VMs.
/// Steps: 0=FileSelect, 1=Preview, 2=Books already in the library (only when the backup has some), 3=Confirm,
/// 4=Progress, 5=Report
/// </summary>
public sealed partial class ImportWizardViewModel : ObservableObject
{
    private const int FileSelectStep = 0;
    private const int PreviewStep = 1;
    private const int MatchedBooksStep = 2;
    private const int ConfirmStep = 3;
    private const int ProgressStep = 4;
    private const int ReportStep = 5;

    private readonly IImportService _importService;
    private readonly IFilePickerService _filePicker;
    private readonly ILookupService _lookupService;
    private readonly ILookupManagementService _lookupManagement;
    private readonly IMessenger _messenger;
    private readonly ISettingsService _settingsService;
    private readonly IWindowService _windowService;
    private CancellationTokenSource? _importCts;

    // What the preview found, and the answers given so far: the confirm step shows the symbols the chosen policy writes.
    private IReadOnlyList<ImportCurrencyRow> _currencies = [];
    private IReadOnlyList<ImportCurrencyRow> _newBookCurrencies = [];
    private readonly Dictionary<string, string> _currencyAnswers = new(StringComparer.Ordinal);

    // Set by WindowService to close the dialog
    public Action<bool?>? CloseDialog { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CurrentStepView))]
    [NotifyPropertyChangedFor(nameof(CanGoBack))]
    [NotifyPropertyChangedFor(nameof(CanGoNext))]
    [NotifyPropertyChangedFor(nameof(ShowCancelButton))]
    [NotifyPropertyChangedFor(nameof(ShowBackButton))]
    [NotifyPropertyChangedFor(nameof(ShowNextButton))]
    [NotifyPropertyChangedFor(nameof(ShowImportButton))]
    [NotifyPropertyChangedFor(nameof(ShowCloseButton))]
    [NotifyPropertyChangedFor(nameof(StepTitle))]
    [NotifyPropertyChangedFor(nameof(StepIndicator))]
    private int _currentStepIndex = 0;

    // Step ViewModels
    public ImportStep1ViewModel Step1 { get; } = new();
    public ImportStep2ViewModel Step2 { get; } = new();
    public ImportMatchedBooksViewModel MatchedBooks { get; } = new();
    public ImportStep3ViewModel Step3 { get; } = new();
    public ImportStep4ViewModel Step4 { get; } = new();
    public ImportStep5ViewModel Step5 { get; } = new();

    /// <summary>Current step VM — bound to ContentControl in the wizard window.</summary>
    public object CurrentStepView => CurrentStepIndex switch
    {
        FileSelectStep => Step1,
        PreviewStep => Step2,
        MatchedBooksStep => MatchedBooks,
        ConfirmStep => Step3,
        ProgressStep => Step4,
        ReportStep => Step5,
        _ => Step1
    };

    /// <summary>True when the backup holds books already in the library, so the wizard asks what to do with them.</summary>
    private bool HasMatchedBooks => MatchedBooks.MatchedBookCount > 0;

    public bool CanGoBack => CurrentStepIndex > FileSelectStep && CurrentStepIndex < ProgressStep;
    public bool CanGoNext => CurrentStepIndex < ConfirmStep && IsCurrentStepValid();
    public bool ShowCancelButton => CurrentStepIndex < ProgressStep;
    public bool ShowBackButton => CanGoBack;
    public bool ShowNextButton => CurrentStepIndex < ConfirmStep;
    public bool ShowImportButton => CurrentStepIndex == ConfirmStep;
    public bool ShowCloseButton => CurrentStepIndex == ReportStep;

    public string StepTitle => CurrentStepIndex switch
    {
        FileSelectStep => Resources.Import_StepTitle_FileSelect,
        PreviewStep => Resources.Import_StepTitle_Preview,
        MatchedBooksStep => Resources.Import_StepTitle_Matched,
        ConfirmStep => Resources.Import_StepTitle_Confirm,
        ProgressStep => Resources.Import_StepTitle_Progress,
        ReportStep => Resources.Import_StepTitle_Complete,
        _ => Resources.Import_StepTitle_Default
    };

    // The step for books already in the library is counted only when the wizard shows it.
    public string StepIndicator => string.Format(
        Resources.Import_StepIndicator,
        CurrentStepIndex + 1 - (!HasMatchedBooks && CurrentStepIndex > MatchedBooksStep ? 1 : 0),
        HasMatchedBooks ? ReportStep + 1 : ReportStep);

    public ImportWizardViewModel(
        IImportService importService,
        IFilePickerService filePicker,
        ILookupService lookupService,
        ILookupManagementService lookupManagement,
        IMessenger messenger,
        ISettingsService settingsService,
        IWindowService windowService)
    {
        _importService = importService;
        _filePicker = filePicker;
        _lookupService = lookupService;
        _lookupManagement = lookupManagement;
        _messenger = messenger;
        _settingsService = settingsService;
        _windowService = windowService;

        // Delegate commands to step VMs so AXAML can bind without parent traversal
        Step1.PickFileCommand = PickFileCommand;
        Step1.PickFolderCommand = PickFolderCommand;
        Step1.CreateCollectionCommand = CreateCollectionCommand;
        Step4.CancelImportCommand = CancelImportCommand;

        Step1.PropertyChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(CanGoNext));
            NextCommand.NotifyCanExecuteChanged();
            CreateCollectionCommand.NotifyCanExecuteChanged();
        };

        Step3.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName != nameof(ImportStep3ViewModel.CurrenciesAnswered)) return;
            OnPropertyChanged(nameof(CanStartImport));
            StartImportCommand.NotifyCanExecuteChanged();
        };

        // Step4 subscribes to ImportProgressMessage
        _messenger.Register<ImportStep4ViewModel, ImportProgressMessage>(Step4, (recipient, msg) =>
        {
            Dispatcher.UIThread.Post(() =>
            {
                recipient.ProgressPercent = msg.Total > 0 ? (double)msg.Processed / msg.Total * 100.0 : 0;
                recipient.ProcessedCount = msg.Processed;
                recipient.TotalCount = msg.Total;
                recipient.CurrentTitle = msg.CurrentTitle.Length > 60
                    ? msg.CurrentTitle[..57] + "..."
                    : msg.CurrentTitle;
            });
        });
    }

    public async Task InitializeAsync()
    {
        await LoadCollectionsAsync();
    }

    /// <summary>(Re)load the collection list; optionally select the collection with <paramref name="selectId"/>.</summary>
    private async Task LoadCollectionsAsync(int? selectId = null)
    {
        var collections = await _lookupService.GetCollectionsAsync();
        Step1.AvailableCollections.Clear();
        foreach (var col in collections)
            Step1.AvailableCollections.Add(col);

        if (selectId is int id)
        {
            var match = Step1.AvailableCollections.FirstOrDefault(c => c.CollectionId == id);
            if (match is not null)
                Step1.SelectedCollection = match;
        }
    }

    private bool CanCreateCollection => !string.IsNullOrWhiteSpace(Step1.NewCollectionName);

    [RelayCommand(CanExecute = nameof(CanCreateCollection))]
    private async Task CreateCollectionAsync()
    {
        var name = Step1.NewCollectionName.Trim();
        try
        {
            var id = await _lookupManagement.AddCollectionAsync(name);
            _messenger.Send(new CollectionsChangedMessage { AddedForImport = id });
            await LoadCollectionsAsync(id);
            Step1.NewCollectionName = string.Empty;
            Step1.ErrorMessage = null;
        }
        catch (Exception)
        {
            // Most commonly a duplicate name; keep the typed text so the user can adjust it.
            Step1.ErrorMessage = Localization.Resources.Import_Step1_CollectionCreateFailed;
        }
    }

    private bool IsCurrentStepValid() => CurrentStepIndex switch
    {
        FileSelectStep => Step1.IsValid,
        PreviewStep => true,
        MatchedBooksStep => true,
        ConfirmStep => true,
        _ => false
    };

    [RelayCommand(CanExecute = nameof(CanGoNext))]
    private async Task NextAsync()
    {
        if (CurrentStepIndex == FileSelectStep)
        {
            // Step 1 → 2: run preview
            Step1.ErrorMessage = null;
            Step2.IsLoading = true;
            CurrentStepIndex = PreviewStep;
            try
            {
                var preview = await _importService.PreviewAsync(
                    Step1.FilePath,
                    Step1.SelectedCollectionId!.Value);

                Step2.Preview = preview;
                Step2.TotalRecords = preview.TotalRecords;
                Step2.AlreadyInLibraryCount = preview.MatchedBookCount;
                Step2.RecordsWithCovers = preview.RecordsWithCovers;
                Step2.RecordsWithIsbn = preview.RecordsWithIsbn;
                Step2.RecordsWithoutIsbn = preview.RecordsWithoutIsbn;
                Step2.BorrowerCount = preview.BorrowerCount;
                Step2.LoanCount = preview.LoanCount;
                Step2.Warnings = preview.Warnings.Select(ImportMessageText.Describe).ToList();
                Step2.SampleRows.Clear();
                foreach (var row in preview.SampleRows)
                    Step2.SampleRows.Add(row);

                MatchedBooks.MatchedBookCount = preview.MatchedBookCount;
                MatchedBooks.Policy = ImportPolicies.Parse(await _settingsService.GetAsync(ImportPolicies.SettingKey));
                MatchedBooks.Fills.Clear();
                foreach (var fill in preview.Fills ?? [])
                    MatchedBooks.Fills.Add(ImportFillText.Describe(fill));
                MatchedBooks.MatchedBooks.Clear();
                foreach (var book in preview.MatchedBooks ?? [])
                    MatchedBooks.MatchedBooks.Add(book);
                Step3.NewBooks.Clear();
                foreach (var book in preview.NewBooks ?? [])
                    Step3.NewBooks.Add(book);
                _currencies = preview.Currencies ?? [];
                _newBookCurrencies = preview.NewBookCurrencies ?? [];
                _currencyAnswers.Clear();
                Step3.Currencies.Clear();
                OnPropertyChanged(nameof(StepIndicator));
            }
            catch (Exception ex)
            {
                Log.Error(ex, "The preview of the Readerware backup failed");
                Step2.IsLoading = false;
                CurrentStepIndex = FileSelectStep;
                Step1.ErrorMessage = ex is FileNotFoundException ? Resources.Import_Step1_NoBookFile : Resources.Import_Step1_PreviewFailed;
                return;
            }
            Step2.IsLoading = false;

            // Populate step 3 summary
            Step3.Summary = string.Format(
                CountedText.Pick(Step2.TotalRecords, Resources.Import_Step3_Summary_One, Resources.Import_Step3_Summary_Other),
                Step2.TotalRecords,
                Step2.RecordsWithIsbn,
                Step2.RecordsWithoutIsbn,
                Step2.AlreadyInLibraryCount,
                Step2.RecordsWithCovers);
        }
        else if (CurrentStepIndex == PreviewStep)
        {
            if (HasMatchedBooks) CurrentStepIndex = MatchedBooksStep;
            else GoToConfirm();
        }
        else if (CurrentStepIndex == MatchedBooksStep)
        {
            GoToConfirm();
        }
    }

    private void GoToConfirm()
    {
        foreach (var (symbol, code) in Step3.CurrencyAnswers)
            _currencyAnswers[symbol] = code;
        Step3.Currencies.Clear();
        foreach (var row in HasMatchedBooks && MatchedBooks.Policy == ImportPolicy.AddNewOnly ? _newBookCurrencies : _currencies)
            Step3.Currencies.Add(new ImportCurrencyChoice(row with { Code = _currencyAnswers.GetValueOrDefault(row.Symbol) ?? row.Code }));
        CurrentStepIndex = ConfirmStep;
    }

    [RelayCommand]
    private void Back()
    {
        if (CanGoBack)
        {
            CurrentStepIndex = CurrentStepIndex == ConfirmStep && !HasMatchedBooks ? PreviewStep : CurrentStepIndex - 1;
            OnPropertyChanged(nameof(CanGoNext));
            NextCommand.NotifyCanExecuteChanged();
            BackCommand.NotifyCanExecuteChanged();
        }
    }

    [RelayCommand]
    private void Cancel()
    {
        CloseDialog?.Invoke(false);
    }

    /// <summary>Every currency symbol answered: until then, the import would leave prices without a currency.</summary>
    public bool CanStartImport => Step3.CurrenciesAnswered;

    [RelayCommand(CanExecute = nameof(CanStartImport))]
    private async Task StartImportAsync()
    {
        // An import may fill in or overwrite books already in the library, which an open editor would write back.
        if (!await _windowService.CloseBookEditorsAsync())
            return;

        CurrentStepIndex = ProgressStep;
        Step4.ProgressPercent = 0;
        Step4.ProcessedCount = 0;
        Step4.TotalCount = Step2.TotalRecords;
        Step4.IsCancelling = false;

        _importCts = new CancellationTokenSource();

        // Progress<T> posts each report to the UI thread's context, ahead of the result's continuation; a second post
        // from the callback would queue it behind the result.
        var progress = new Progress<ImportProgress>(p =>
        {
            Step4.ProgressPercent = p.Total > 0 ? (double)p.Processed / p.Total * 100.0 : 0;
            Step4.ProcessedCount = p.Processed;
            Step4.TotalCount = p.Total;
            Step4.CurrentTitle = p.CurrentTitle.Length > 60 ? p.CurrentTitle[..57] + "..." : p.CurrentTitle;
        });

        ImportResult result;
        try
        {
            // The choice is remembered, and the import reads it, so nothing is imported when it cannot be saved. With no
            // book already in the library it does not apply.
            if (HasMatchedBooks)
                await _settingsService.SetAsync(ImportPolicies.SettingKey, ImportPolicies.ToSetting(MatchedBooks.Policy));

            result = await Task.Run(async () => await _importService.ImportAsync(
                Step1.FilePath,
                Step1.SelectedCollectionId!.Value,
                progress,
                Step3.CurrencyAnswers,
                _importCts.Token));
        }
        catch (OperationCanceledException)
        {
            result = new ImportResult(
                Step4.ProcessedCount, 0, 0, 0, true, System.Array.Empty<ImportMessage>());
        }
        catch (Exception ex)
        {
            Log.Error(ex, "The Readerware import failed");
            result = new ImportResult(
                0, 0, 0, 0, false,
                new[] { new ImportMessage(ImportMessageKind.ImportFailed) });
        }

        Step5.Result = result;
        Step5.Imported = result.Imported;
        Step5.Updated = result.Updated;
        Step5.Skipped = result.Skipped;
        Step5.FlaggedNoIsbn = result.FlaggedNoIsbn;
        Step5.BorrowersAdded = result.BorrowersAdded;
        Step5.BorrowersAlreadyPresent = result.BorrowersAlreadyPresent;
        Step5.LoansAdded = result.LoansAdded;
        Step5.LoansAlreadyPresent = result.LoansAlreadyPresent;
        Step5.WasCancelled = result.WasCancelled;
        Step5.Errors = result.Messages.Where(message => message.IsFailure).Select(ImportMessageText.Describe).ToList();
        Step5.Notes = result.Messages.Where(message => !message.IsFailure).Select(ImportMessageText.Describe).ToList();
        Step5.Fills.Clear();
        foreach (var fill in result.Fills ?? [])
            Step5.Fills.Add(ImportFillText.Describe(fill));

        CurrentStepIndex = ReportStep;
    }

    [RelayCommand]
    private void CancelImport()
    {
        Step4.IsCancelling = true;
        _importCts?.Cancel();
    }

    [RelayCommand]
    private void Close()
    {
        CloseDialog?.Invoke(true);
    }

    [RelayCommand]
    private async Task PickFileAsync()
    {
        var path = await _filePicker.PickFileAsync(Localization.Resources.FilePicker_SelectReaderwareBackup, new[] { "*.zip" });
        if (path is not null)
        {
            Step1.FilePath = path;
            Step1.ErrorMessage = null;
        }
    }

    [RelayCommand]
    private async Task PickFolderAsync()
    {
        var path = await _filePicker.PickFolderAsync(Localization.Resources.FilePicker_SelectReaderwareFolder);
        if (path is not null)
        {
            Step1.FilePath = path;
            Step1.ErrorMessage = null;
        }
    }
}

// ─── Step ViewModels ─────────────────────────────────────────────────────────
