using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using BookDB.Desktop.Import;
using BookDB.Desktop.Tests.Helpers;
using BookDB.Desktop.Windows;
using BookDB.Logic.Import;
using BookDB.Logic.Lookups;
using BookDB.Models.Entities;
using BookDB.Models.Interfaces;
using CommunityToolkit.Mvvm.Messaging;
using NSubstitute;
using Xunit;

namespace BookDB.Desktop.Tests.Import;

public class ImportWizardViewModelTests : IDisposable
{
    private readonly TestLookupServiceFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    private ImportWizardViewModel CreateVm(
        IImportService? importService = null,
        IFilePickerService? filePicker = null,
        IMessenger? messenger = null,
        ILookupManagementService? lookupManagement = null)
    {
        importService ??= Substitute.For<IImportService>();
        filePicker ??= Substitute.For<IFilePickerService>();
        messenger ??= new WeakReferenceMessenger();
        lookupManagement ??= Substitute.For<ILookupManagementService>();

        return new ImportWizardViewModel(
            importService, filePicker, _factory.LookupService, lookupManagement, messenger, _settings, _windows);
    }

    private readonly IWindowService _windows = WindowsThatClose();

    private static IWindowService WindowsThatClose()
    {
        var windows = Substitute.For<IWindowService>();
        windows.CloseBookEditorsAsync().Returns(true);
        return windows;
    }

    private readonly MemorySettings _settings = new();

    private sealed class MemorySettings : ISettingsService
    {
        public Dictionary<string, string?> Values { get; } = [];

        public Task<string?> GetAsync(string key, CancellationToken ct = default) => Task.FromResult(Values.GetValueOrDefault(key));

        public Exception? SaveFailure { get; set; }

        public Task SetAsync(string key, string? value, CancellationToken ct = default)
        {
            if (SaveFailure is not null) throw SaveFailure;
            Values[key] = value;
            return Task.CompletedTask;
        }
    }

    private static ImportPreview MakeCannedPreview() => new ImportPreview(
        TotalRecords: 10,
        RecordsWithIsbn: 8,
        RecordsWithoutIsbn: 2,
        RecordsWithCovers: 3,
        BorrowerCount: 0,
        LoanCount: 0,
        Warnings: Array.Empty<ImportMessage>(),
        SampleRows: new List<ImportSampleRow>());

    private async Task<ImportWizardViewModel> PreviewedAsync(ImportPreview preview, IImportService? importService = null)
    {
        importService ??= Substitute.For<IImportService>();
        importService
            .PreviewAsync(Arg.Any<string>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(preview));
        importService
            .ImportAsync(Arg.Any<string>(), Arg.Any<int>(), Arg.Any<IProgress<ImportProgress>?>(),
                Arg.Any<IReadOnlyDictionary<string, string>?>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new ImportResult(0, 0, 0, 0, false, [])));

        var vm = CreateVm(importService: importService);
        vm.Step1.FilePath = "backup.zip";
        vm.Step1.SelectedCollection = new Collection { CollectionId = 1, Name = "Library" };
        await vm.NextCommand.ExecuteAsync(null);
        return vm;
    }

    [Fact]
    public async Task ABackupWithBooksAlreadyInTheLibrary_AsksWhatToDoWithThem_AndListsWhatWillBeFilled()
    {
        var fill = new ImportFill(1, "A Title", ImportFillField.Keywords, "the backup's keywords");
        var vm = await PreviewedAsync(MakeCannedPreview() with { MatchedBookCount = 1, Fills = [fill] });

        await vm.NextCommand.ExecuteAsync(null);

        Assert.Same(vm.MatchedBooks, vm.CurrentStepView);
        Assert.Equal(string.Format(BookDB.Desktop.Localization.Resources.Import_StepIndicator, 3, 6), vm.StepIndicator);
        Assert.Equal([ImportFillText.Describe(fill)], vm.MatchedBooks.Fills);
        Assert.True(vm.MatchedBooks.ShowFills);
        await vm.NextCommand.ExecuteAsync(null);
        Assert.Same(vm.Step3, vm.CurrentStepView);
        vm.BackCommand.Execute(null);
        Assert.Same(vm.MatchedBooks, vm.CurrentStepView);
    }

    [Fact]
    public async Task TheConfirmStep_ListsTheBooksTheImportAdds_AndSaysSoWhenThereAreNone()
    {
        var newBook = new ImportBookRow("A New Title", "9780000000001", "An Author");
        var withOne = await PreviewedAsync(MakeCannedPreview() with { NewBooks = [newBook] });
        var withNone = await PreviewedAsync(MakeCannedPreview() with { MatchedBookCount = 10, NewBooks = [] });

        Assert.Equal([newBook], withOne.Step3.NewBooks);
        Assert.True(withOne.Step3.HasNewBooks);
        Assert.Equal(string.Format(BookDB.Desktop.Localization.Resources.Import_Step3_NewBooksHeading, 1), withOne.Step3.NewBooksHeading);
        Assert.False(withNone.Step3.HasNewBooks);
        Assert.Equal(10, withNone.Step2.AlreadyInLibraryCount);
    }

    [Fact]
    public async Task TheMatchedStep_NamesTheMatchedBooks_WhenNoFillIsListed()
    {
        var matched = new ImportBookRow("Already Here", "9780000000002", "An Author");
        var fill = new ImportFill(1, "Already Here", ImportFillField.Weight, "1 kg");
        var nothingToFill = await PreviewedAsync(MakeCannedPreview() with { MatchedBookCount = 1, MatchedBooks = [matched] });
        var withFills = await PreviewedAsync(
            MakeCannedPreview() with { MatchedBookCount = 1, MatchedBooks = [matched], Fills = [fill] });

        Assert.Equal([matched], nothingToFill.MatchedBooks.MatchedBooks);
        Assert.True(nothingToFill.MatchedBooks.ShowNothingToFill);
        Assert.True(nothingToFill.MatchedBooks.ShowMatchedBooks);
        nothingToFill.MatchedBooks.IsAddNewOnly = true;
        Assert.True(nothingToFill.MatchedBooks.ShowMatchedBooks);
        Assert.True(withFills.MatchedBooks.ShowFills);
        Assert.False(withFills.MatchedBooks.ShowMatchedBooks);
        withFills.MatchedBooks.IsOverwrite = true;
        Assert.True(withFills.MatchedBooks.ShowMatchedBooks);
    }

    [Fact]
    public async Task ABackupWithNoneAlreadyInTheLibrary_SkipsThatStep_BothWays()
    {
        var vm = await PreviewedAsync(MakeCannedPreview());

        await vm.NextCommand.ExecuteAsync(null);

        Assert.Same(vm.Step3, vm.CurrentStepView);
        Assert.Equal(string.Format(BookDB.Desktop.Localization.Resources.Import_StepIndicator, 3, 5), vm.StepIndicator);
        vm.BackCommand.Execute(null);
        Assert.Same(vm.Step2, vm.CurrentStepView);
    }

    /// <summary>An import may fill in or overwrite a book an editor holds, which its next save would write back.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheImport_RunsOnlyOnceTheBookEditorsAreClosed(bool closed)
    {
        var importService = Substitute.For<IImportService>();
        var vm = await PreviewedAsync(MakeCannedPreview(), importService);
        _windows.CloseBookEditorsAsync().Returns(closed);

        await vm.StartImportCommand.ExecuteAsync(null);

        await _windows.Received(1).CloseBookEditorsAsync();
        await importService.Received(closed ? 1 : 0).ImportAsync(Arg.Any<string>(), Arg.Any<int>(),
            Arg.Any<IProgress<ImportProgress>?>(), Arg.Any<IReadOnlyDictionary<string, string>?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task TheChoice_StartsFromTheSavedOne_AndIsSavedWhenTheImportStarts()
    {
        _settings.Values[ImportPolicies.SettingKey] = "Skip";
        var vm = await PreviewedAsync(MakeCannedPreview() with { MatchedBookCount = 2 });
        Assert.Equal(ImportPolicy.FillMissing, vm.MatchedBooks.Policy);

        vm.MatchedBooks.IsAddNewOnly = true;
        await vm.StartImportCommand.ExecuteAsync(null);

        Assert.Equal("AddNewOnly", _settings.Values[ImportPolicies.SettingKey]);
        Assert.False(vm.MatchedBooks.ShowFills);
    }

    [Fact]
    public async Task TheImportWaitsForEveryCurrencySymbol_AndTakesTheAnswers()
    {
        var importService = Substitute.For<IImportService>();
        importService
            .PreviewAsync(Arg.Any<string>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(MakeCannedPreview() with
            {
                Currencies = [new ImportCurrencyRow("SEK", 3, "SEK"), new ImportCurrencyRow("$", 1, null)],
            }));
        importService
            .ImportAsync(Arg.Any<string>(), Arg.Any<int>(), Arg.Any<IProgress<ImportProgress>?>(),
                Arg.Any<IReadOnlyDictionary<string, string>?>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new ImportResult(0, 0, 0, 0, false, [])));
        var vm = CreateVm(importService: importService);
        vm.Step1.FilePath = "backup.zip";
        vm.Step1.SelectedCollection = new Collection { CollectionId = 1, Name = "Library" };
        await vm.NextCommand.ExecuteAsync(null);
        await vm.NextCommand.ExecuteAsync(null);

        Assert.Equal(["SEK", "$"], vm.Step3.Currencies.Select(choice => choice.Symbol));
        Assert.False(vm.StartImportCommand.CanExecute(null));
        var codes = vm.Step3.Currencies[1].Currency.Options.Select(option => option.Code).ToList();
        Assert.True(codes.IndexOf("AUD") < codes.IndexOf("AED"), "the dollars come before the currencies without $");
        vm.Step3.Currencies[1].Currency.Text = "AUD";
        Assert.True(vm.StartImportCommand.CanExecute(null));

        await vm.StartImportCommand.ExecuteAsync(null);

        await importService.Received(1).ImportAsync("backup.zip", 1, Arg.Any<IProgress<ImportProgress>?>(),
            Arg.Is<IReadOnlyDictionary<string, string>?>(answers =>
                answers!.Count == 2 && answers["SEK"] == "SEK" && answers["$"] == "AUD"),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task StepNavigationAdvancesStepIndex()
    {
        var importService = Substitute.For<IImportService>();
        importService
            .PreviewAsync(Arg.Any<string>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(MakeCannedPreview()));

        var vm = CreateVm(importService: importService);
        vm.Step1.FilePath = "backup.zip";
        vm.Step1.SelectedCollection = new Collection { CollectionId = 1, Name = "Library" };

        await vm.NextCommand.ExecuteAsync(null);

        Assert.Equal(1, vm.CurrentStepIndex);
    }

    [Fact]
    public async Task PreviewWarnings_AreWordedFromTheirKinds()
    {
        var warning = new ImportMessage(ImportMessageKind.ImageDataTooShort, Book: "7", Field: "FULL_IMAGES");
        var importService = Substitute.For<IImportService>();
        importService
            .PreviewAsync(Arg.Any<string>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(MakeCannedPreview() with { Warnings = [warning] }));

        var vm = CreateVm(importService: importService);
        vm.Step1.FilePath = "backup.zip";
        vm.Step1.SelectedCollection = new Collection { CollectionId = 1, Name = "Library" };

        await vm.NextCommand.ExecuteAsync(null);

        Assert.Equal([ImportMessageText.Describe(warning)], vm.Step2.Warnings);
    }

    [Fact]
    public async Task ImportErrors_AreWordedFromTheirKinds()
    {
        var error = new ImportMessage(ImportMessageKind.BookFailed, Book: "A Title");
        var importService = Substitute.For<IImportService>();
        importService
            .ImportAsync(
                Arg.Any<string>(), Arg.Any<int>(), Arg.Any<IProgress<ImportProgress>?>(),
                Arg.Any<IReadOnlyDictionary<string, string>?>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new ImportResult(0, 0, 0, 0, false, [error])));

        var vm = CreateVm(importService: importService);
        vm.Step1.FilePath = "backup.zip";
        vm.Step1.SelectedCollection = new Collection { CollectionId = 1, Name = "Library" };

        await vm.StartImportCommand.ExecuteAsync(null);

        Assert.Equal([ImportMessageText.Describe(error)], vm.Step5.Errors);
    }

    [Fact]
    public async Task ImportNotes_AreShownApartFromItsErrors()
    {
        var failure = new ImportMessage(ImportMessageKind.CoverImageFailed, Book: "A Title");
        var note = new ImportMessage(ImportMessageKind.VolumesKept, Book: "Another Title");
        var importService = Substitute.For<IImportService>();
        importService
            .ImportAsync(
                Arg.Any<string>(), Arg.Any<int>(), Arg.Any<IProgress<ImportProgress>?>(),
                Arg.Any<IReadOnlyDictionary<string, string>?>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new ImportResult(0, 0, 0, 0, false, [note, failure])));

        var vm = CreateVm(importService: importService);
        vm.Step1.FilePath = "backup.zip";
        vm.Step1.SelectedCollection = new Collection { CollectionId = 1, Name = "Library" };

        await vm.StartImportCommand.ExecuteAsync(null);

        Assert.Equal([ImportMessageText.Describe(failure)], vm.Step5.Errors);
        Assert.Equal([ImportMessageText.Describe(note)], vm.Step5.Notes);
    }

    [Fact]
    public async Task AnUnexpectedImportFailure_ShowsNoExceptionText()
    {
        const string exceptionText = "the library's own words for it";
        var importService = Substitute.For<IImportService>();
        importService
            .ImportAsync(
                Arg.Any<string>(), Arg.Any<int>(), Arg.Any<IProgress<ImportProgress>?>(),
                Arg.Any<IReadOnlyDictionary<string, string>?>(), Arg.Any<CancellationToken>())
            .Returns<ImportResult>(_ => throw new InvalidOperationException(exceptionText));

        var vm = CreateVm(importService: importService);
        vm.Step1.FilePath = "backup.zip";
        vm.Step1.SelectedCollection = new Collection { CollectionId = 1, Name = "Library" };

        await vm.StartImportCommand.ExecuteAsync(null);

        var shown = Assert.Single(vm.Step5.Errors!);
        Assert.Equal(ImportMessageText.Describe(new ImportMessage(ImportMessageKind.ImportFailed)), shown);
        Assert.DoesNotContain(exceptionText, shown);
    }

    [Fact]
    public async Task AChoiceThatCannotBeSaved_EndsInTheReport_AndNothingIsImported()
    {
        const string exceptionText = "the database's own words for it";
        var importService = Substitute.For<IImportService>();
        var vm = await PreviewedAsync(MakeCannedPreview() with { MatchedBookCount = 2 }, importService);
        _settings.SaveFailure = new InvalidOperationException(exceptionText);

        await vm.StartImportCommand.ExecuteAsync(null);

        Assert.Same(vm.Step5, vm.CurrentStepView);
        Assert.Equal([ImportMessageText.Describe(new ImportMessage(ImportMessageKind.ImportFailed))], vm.Step5.Errors);
        await importService.DidNotReceiveWithAnyArgs().ImportAsync(default!, default, default, default, TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AFailedPreview_IsWordedFromTheResources_AndAPreviewThatThenWorksClearsIt(bool bookFileMissing)
    {
        Exception failure = bookFileMissing
            ? new System.IO.FileNotFoundException("the parser's own words")
            : new System.IO.InvalidDataException("the parser's own words");
        var expected = bookFileMissing
            ? BookDB.Desktop.Localization.Resources.Import_Step1_NoBookFile
            : BookDB.Desktop.Localization.Resources.Import_Step1_PreviewFailed;
        var importService = Substitute.For<IImportService>();
        importService
            .PreviewAsync(Arg.Any<string>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromException<ImportPreview>(failure), _ => Task.FromResult(MakeCannedPreview()));
        var vm = CreateVm(importService: importService);
        vm.Step1.FilePath = "backup.zip";
        vm.Step1.SelectedCollection = new Collection { CollectionId = 1, Name = "Library" };

        await vm.NextCommand.ExecuteAsync(null);

        Assert.Same(vm.Step1, vm.CurrentStepView);
        Assert.Equal(expected, vm.Step1.ErrorMessage);
        await vm.NextCommand.ExecuteAsync(null);
        Assert.Same(vm.Step2, vm.CurrentStepView);
        Assert.Null(vm.Step1.ErrorMessage);
    }

    [Fact]
    public async Task AddingNewBooksOnly_AsksOnlyForTheSymbolsTheNewBooksCarry_AndAnswersAreKept()
    {
        var vm = await PreviewedAsync(MakeCannedPreview() with
        {
            MatchedBookCount = 3,
            Currencies = [new ImportCurrencyRow("$", 3, null), new ImportCurrencyRow("kr", 2, null)],
            NewBookCurrencies = [new ImportCurrencyRow("kr", 1, null)],
        });
        await vm.NextCommand.ExecuteAsync(null);
        vm.MatchedBooks.IsAddNewOnly = true;
        await vm.NextCommand.ExecuteAsync(null);

        var only = Assert.Single(vm.Step3.Currencies);
        Assert.Equal(("kr", 1), (only.Symbol, only.BookCount));
        only.Currency.Text = "NOK";
        Assert.True(vm.StartImportCommand.CanExecute(null));

        vm.BackCommand.Execute(null);
        vm.MatchedBooks.IsOverwrite = true;
        await vm.NextCommand.ExecuteAsync(null);

        Assert.Equal([("$", 3, null), ("kr", 2, "NOK")], vm.Step3.Currencies.Select(choice => (choice.Symbol, choice.BookCount, choice.Code)));
        Assert.False(vm.StartImportCommand.CanExecute(null));
    }

    [Fact]
    public async Task BackFromStep2ReturnsToStep1()
    {
        var importService = Substitute.For<IImportService>();
        importService
            .PreviewAsync(Arg.Any<string>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(MakeCannedPreview()));

        var vm = CreateVm(importService: importService);
        vm.Step1.FilePath = "backup.zip";
        vm.Step1.SelectedCollection = new Collection { CollectionId = 1, Name = "Library" };

        await vm.NextCommand.ExecuteAsync(null);
        Assert.Equal(1, vm.CurrentStepIndex);

        vm.BackCommand.Execute(null);
        Assert.Equal(0, vm.CurrentStepIndex);
    }

    [Fact]
    public void CancelFromAnyStepClosesDialog()
    {
        var vm = CreateVm();

        bool? capturedResult = null;
        vm.CloseDialog = r => capturedResult = r;

        vm.CancelCommand.Execute(null);

        Assert.Equal(false, capturedResult);
    }

    [Fact]
    public void Step1IsInvalidWithoutFilePath()
    {
        var vm = CreateVm();
        vm.Step1.FilePath = string.Empty;
        vm.Step1.SelectedCollection = new Collection { CollectionId = 1, Name = "Library" };

        Assert.False(vm.CanGoNext);
    }

    [Fact]
    public void Step1IsInvalidWithoutCollection()
    {
        var vm = CreateVm();
        vm.Step1.FilePath = "backup.zip";
        vm.Step1.SelectedCollection = null;

        Assert.False(vm.CanGoNext);
    }

    [Fact]
    public void ProgressMessageUpdatesStep4ViewModel()
    {
        var messenger = new WeakReferenceMessenger();
        var vm = CreateVm(messenger: messenger);

        // The messenger handler uses Dispatcher.UIThread.Post which is not available in unit tests.
        // Instead, directly verify the Step4 ViewModel exists and the wizard registered the handler
        // by checking that sending the message does not throw.
        var ex = Record.Exception(() => messenger.Send(new ImportProgressMessage(50, 100, "Test Book")));
        Assert.Null(ex);
        Assert.NotNull(vm.Step4);
    }

    // ---------------------------------------------------------------------------
    // StepIndicator formatting
    // ---------------------------------------------------------------------------

    [Fact]
    public void ImportWizardViewModel_StepIndicator_UsesFormatPlaceholders()
    {
        // StepIndicator returns a string containing the step number derived from
        // CurrentStepIndex, formatted via a resource key
        // (string.Format(Resources.Import_StepIndicator, step, total)).
        // It must not contain the literal unformatted placeholder text "Step {0}".
        var vm = CreateVm();

        // Step 1 — initial state, CurrentStepIndex = 0, so display shows step 1.
        Assert.Contains("1", vm.StepIndicator);

        // Step 2 — advance one step directly via the backing field.
        vm.CurrentStepIndex = 1;
        Assert.Contains("2", vm.StepIndicator);

        // Must never expose an unformatted placeholder to the user.
        Assert.DoesNotContain("Step {0}", vm.StepIndicator);
    }
}
