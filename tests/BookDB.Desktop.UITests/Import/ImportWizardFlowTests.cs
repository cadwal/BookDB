using BookDB.Desktop.Startup;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using BookDB.Data.DbContexts;
using BookDB.Desktop.Books;
using BookDB.Desktop.Import;
using BookDB.Desktop.Localization;
using BookDB.Desktop.Shell;
using BookDB.Desktop.UITests.Harness;
using BookDB.Logic.Import;
using BookDB.Models.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;
using BookDB.TestSupport;

namespace BookDB.Desktop.UITests.Import;

/// <summary>
/// Import wizard journey over a real (minimal) Readerware backup folder, with only the OS file picker faked:
/// file select gates Next on both a backup path and a collection (including the inline collection create and its
/// duplicate-name error), preview reads the parsed counts through the real parser, Back retains the choices, the
/// confirm step states the numbers, and the import itself runs against the temp database — new books land with
/// their contributor, cover and collection, the colliding ISBN is not imported twice, and the report shows it all.
/// The step panes are realized through the production <see cref="ViewLocator"/>, exactly as the app composes them.
/// </summary>
public sealed class ImportWizardFlowTests : HeadlessTest, IDisposable
{
    private const string AlphaIsbn = "9789100012345";
    private const string CollidingIsbn = "9789100000011";

    private readonly List<string> _tempDirs = [];

    public void Dispose()
    {
        foreach (var dir in _tempDirs)
            try { Directory.Delete(dir, recursive: true); } catch { /* best effort */ }
    }

    [Fact]
    public async Task WholeJourney_PickPreviewConfirmImport_PersistsTheBackupAndReports()
    {
        var ct = TestContext.Current.CancellationToken;
        var backup = CreateBackupFolder();
        var picker = Substitute.For<IFilePickerService>();
        picker.PickFolderAsync(Arg.Any<string>()).Returns(backup);

        await RunUi(async () =>
        {
            using var host = TestHost.Create(s => s.AddSingleton(picker));
            await SeedData.AddBookAsync(host, "Already Here", CollidingIsbn, ct);
            var (vm, window, dialogResult) = await OpenAsync(host);

            // File select: only Cancel and a disabled Next are offered until path and collection are both chosen.
            AssertChrome(window, Resources.Import_StepTitle_FileSelect, step: 1);
            var next = window.ButtonFor(vm.NextCommand);
            Assert.True(window.ButtonFor(vm.CancelCommand).IsVisible);
            Assert.False(window.ButtonFor(vm.BackCommand).IsVisible);
            Assert.False(window.ButtonFor(vm.StartImportCommand).IsVisible);
            Assert.False(window.ButtonFor(vm.CloseCommand).IsVisible);
            Assert.False(next.IsEffectivelyEnabled);

            await Ui.ClickAsync(window.ButtonFor(vm.PickFolderCommand));
            var step1 = window.Find<ImportStep1View>();
            Assert.Equal(backup, step1.Find<TextBox>().Text); // the read-only path box shows the picked folder
            Assert.False(next.IsEffectivelyEnabled);          // still no collection

            // Creating a collection under an already-taken name fails inline and keeps the typed text.
            var nameBox = step1.Descendants<TextBox>()
                .Single(b => b.PlaceholderText == Resources.Import_Step1_NewCollectionWatermark);
            var createButton = step1.ButtonFor(vm.CreateCollectionCommand);
            var takenName = vm.Step1.AvailableCollections[0].Name;
            window.TypeInto(nameBox, takenName);
            await Ui.ClickAsync(createButton);
            Assert.Contains(step1.Descendants<TextBlock>(),
                t => t.IsVisible && t.Text == Resources.Import_Step1_CollectionCreateFailed);
            Assert.Equal(takenName, nameBox.Text);

            // A fresh name succeeds: created, auto-selected, error cleared, input reset — and Next opens up.
            Ui.RetypeInto(window, nameBox, "Imported Books");
            await Ui.ClickAsync(createButton);
            Assert.Equal("Imported Books", vm.Step1.SelectedCollection?.Name);
            Assert.True(string.IsNullOrEmpty(nameBox.Text));
            Assert.False(createButton.IsEffectivelyEnabled);
            Assert.DoesNotContain(step1.Descendants<TextBlock>(),
                t => t.IsVisible && t.Text == Resources.Import_Step1_CollectionCreateFailed);

            // Preview: the counts come from the real parser reading the UTF-16BE backup files.
            await Ui.ClickAsync(next);
            AssertChrome(window, Resources.Import_StepTitle_Preview, step: 2, of: 6); // a book is already in the library
            Assert.Equal(3, vm.Step2.TotalRecords);
            Assert.Equal(2, vm.Step2.RecordsWithIsbn);
            Assert.Equal(1, vm.Step2.RecordsWithoutIsbn);
            Assert.Equal(1, vm.Step2.AlreadyInLibraryCount); // "Imported Beta" collides with the seeded ISBN
            Assert.Equal(1, vm.Step2.RecordsWithCovers);
            Assert.Equal(3, vm.Step2.SampleRows.Count);
            Assert.Equal("Jane Writer", vm.Step2.SampleRows[0].AuthorDisplay); // resolved via the CONTRIBUTOR file
            Assert.True(vm.Step2.SampleRows[0].HasCover);
            Assert.False(window.Find<ImportStep2View>().Find<Expander>().IsVisible); // clean backup → no notices

            // Back returns to file select with everything retained; Next re-runs the preview.
            var back = window.ButtonFor(vm.BackCommand);
            Assert.True(back.IsVisible);
            await Ui.ClickAsync(back);
            AssertChrome(window, Resources.Import_StepTitle_FileSelect, step: 1, of: 6);
            Assert.Equal(backup, vm.Step1.FilePath);
            Assert.Equal("Imported Books", vm.Step1.SelectedCollection?.Name);
            await Ui.ClickAsync(next);
            await Ui.ClickAsync(next);

            // The book already in the library: the choice, filling in by default, and every fill listed before anything
            // is written. Adding new books only says what it leaves, and lists the matched books instead of the fills.
            AssertChrome(window, Resources.Import_StepTitle_Matched, step: 3, of: 6);
            var matched = window.Find<ImportMatchedBooksView>();
            Assert.Contains(matched.Descendants<TextBlock>(),
                t => t.IsVisible && t.Text == string.Format(Resources.Import_Matched_Heading, 1));
            RadioButton Choice(string label) => matched.Descendants<RadioButton>().Single(r => (string?)r.Content == label);
            Assert.True(Choice(Resources.ImportPolicy_FillMissing).IsChecked);
            var fillsGrid = matched.Find<DataGrid>();
            var matchedBooksGrid = matched.Descendants<DataGrid>().Single(grid => grid.ItemsSource == vm.MatchedBooks.MatchedBooks);
            Assert.True(fillsGrid.IsEffectivelyVisible);
            Assert.False(matchedBooksGrid.IsEffectivelyVisible);
            Assert.Contains(vm.MatchedBooks.Fills, row => row.Book == "Imported Beta"
                && row.Field == Resources.ManageLookups_Tab_Person && row.Value == "Jane Writer");
            Assert.Equal(vm.MatchedBooks.Fills.Count, fillsGrid.ItemsSource!.Cast<object>().Count());
            window.Click(Choice(Resources.ImportPolicy_AddNewOnly));
            Assert.False(fillsGrid.IsEffectivelyVisible);
            Assert.Contains(matched.Descendants<TextBlock>(),
                t => t.IsEffectivelyVisible && t.Text == Resources.Import_Matched_AddNewOnlyNote);
            Assert.True(matchedBooksGrid.IsEffectivelyVisible);
            Assert.Equal(["Imported Beta"], matchedBooksGrid.ItemsSource!.Cast<ImportBookRow>().Select(book => book.Title));
            window.Click(Choice(Resources.ImportPolicy_FillMissing));
            Assert.True(fillsGrid.IsEffectivelyVisible);
            await using (var db = await host.Resolve<IDbContextFactory<BookDbContext>>().CreateDbContextAsync(ct))
                Assert.False(await db.BookContributors.AnyAsync(ct)); // the preview wrote nothing
            await Ui.ClickAsync(next);

            // Confirm: the summary states the preview numbers and lists the books the import adds; Next gives way to the
            // Import button.
            AssertChrome(window, Resources.Import_StepTitle_Confirm, step: 4, of: 6);
            var confirm = window.Find<ImportStep3View>();
            Assert.Contains(confirm.Descendants<TextBlock>(),
                t => t.IsVisible && t.Text == string.Format(CountedText.Pick(3, Resources.Import_Step3_Summary_One, Resources.Import_Step3_Summary_Other), 3, 2, 1, 1, 1));
            Assert.Contains(confirm.Descendants<TextBlock>(),
                t => t.IsEffectivelyVisible && t.Text == string.Format(Resources.Import_Step3_NewBooksHeading, 2));
            Assert.DoesNotContain(confirm.Descendants<TextBlock>(),
                t => t.IsEffectivelyVisible && t.Text == Resources.Import_Step3_NoNewBooks);
            var newBooksGrid = confirm.Find<DataGrid>();
            Assert.True(newBooksGrid.IsEffectivelyVisible);
            Assert.Equal(["Imported Alpha", "No Isbn Gamma"],
                newBooksGrid.ItemsSource!.Cast<ImportBookRow>().Select(book => book.Title));
            Assert.False(next.IsVisible);
            var import = window.ButtonFor(vm.StartImportCommand);
            Assert.True(import.IsVisible);

            // Import for real, filling in the book already in the library.
            await Ui.ClickAsync(import);
            AssertChrome(window, Resources.Import_StepTitle_Complete, step: 6, of: 6);
            await Ui.PumpUntil(() => vm.Step4.ProcessedCount == 3, ct);
            Assert.Equal(3, vm.Step4.TotalCount);

            // Report: two new books, the colliding one never re-imported but filled in as listed, the ISBN-less one
            // flagged; the choice is remembered.
            Assert.Equal(2, vm.Step5.Imported);
            Assert.Equal(1, vm.Step5.FlaggedNoIsbn);
            Assert.Equal(1, vm.Step5.Updated);
            Assert.Equal(vm.MatchedBooks.Fills, vm.Step5.Fills);
            Assert.Contains(window.Find<ImportStep5View>().Descendants<Expander>(),
                e => e.IsVisible && (string?)e.Header == string.Format(Resources.Import_Step5_Filled, vm.Step5.Fills.Count));
            Assert.Equal("FillMissing", await host.Resolve<BookDB.Logic.Lookups.ISettingsService>().GetAsync("Import.OverwritePolicy", ct));
            Assert.False(vm.Step5.WasCancelled);
            Assert.Empty(vm.Step5.Errors!);
            // The cancelled banner toggles on its parent Border, so effective visibility is what the user sees.
            Assert.DoesNotContain(window.Find<ImportStep5View>().Descendants<TextBlock>(),
                t => t.IsEffectivelyVisible && t.Text == Resources.Import_Step5_Cancelled);

            // The data actually landed: contributor, cover image and collection on the new book; one ISBN owner.
            var factory = host.Resolve<IDbContextFactory<BookDbContext>>();
            await using (var db = await factory.CreateDbContextAsync(ct))
            {
                var alpha = await db.Books.SingleAsync(b => b.Title == "Imported Alpha", ct);
                Assert.Equal(AlphaIsbn, alpha.Isbn);
                Assert.Equal(vm.Step1.SelectedCollectionId, alpha.CollectionId);
                Assert.True(await db.BookContributors.AnyAsync(
                    bc => bc.BookId == alpha.BookId && bc.Person!.DisplayName == "Jane Writer", ct));
                Assert.Equal(1, await db.BookImages.CountAsync(i => i.BookId == alpha.BookId, ct));
                Assert.True(await db.Books.AnyAsync(b => b.Title == "No Isbn Gamma", ct));
                var alreadyHere = await db.Books.SingleAsync(b => b.Isbn == CollidingIsbn, ct);
                Assert.Equal("Already Here", alreadyHere.Title);
                Assert.True(await db.BookContributors.AnyAsync(
                    bc => bc.BookId == alreadyHere.BookId && bc.Person!.DisplayName == "Jane Writer", ct));
            }

            var close = window.ButtonFor(vm.CloseCommand);
            Assert.True(close.IsVisible);
            await Ui.ClickAsync(close);
            Assert.True(dialogResult());
        });
    }

    [Fact]
    public async Task ACollectionCreatedInTheWizard_IsListedAndSelectedInTheMainWindow_WithItsImportedBooks()
    {
        var ct = TestContext.Current.CancellationToken;
        var backup = CreateBackupFolder();
        var picker = Substitute.For<IFilePickerService>();
        picker.PickFolderAsync(Arg.Any<string>()).Returns(backup);

        await RunUi(async () =>
        {
            using var host = TestHost.Create(s => s.AddSingleton(picker));
            var main = host.Resolve<MainWindowViewModel>();
            await main.InitializeAsync(ct);
            // One collection left out on purpose, which must stay out.
            main.CollectionSelector.CollectionItems[0].IsSelected = false;
            var leftOut = main.CollectionSelector.CollectionItems[0].Id;
            var (vm, window, _) = await OpenAsync(host);
            await Ui.ClickAsync(window.ButtonFor(vm.PickFolderCommand));
            vm.Step1.NewCollectionName = "Imported Books";
            await Ui.ClickAsync(window.ButtonFor(vm.CreateCollectionCommand));
            var created = vm.Step1.SelectedCollectionId;

            await Ui.PumpUntil(() => main.CollectionSelector.CollectionItems.Any(item => item.Id == created && item.IsSelected), ct);
            Assert.False(main.CollectionSelector.CollectionItems.Single(item => item.Id == leftOut).IsSelected);
            await Ui.PumpUntil(() => main.BookList.CollectionMenuEntries.Any(entry => entry.Name == "Imported Books"), ct);

            await Ui.ClickAsync(window.ButtonFor(vm.NextCommand));
            await Ui.ClickAsync(window.ButtonFor(vm.NextCommand));
            await Ui.ClickAsync(window.ButtonFor(vm.StartImportCommand));
            await Ui.PumpUntil(() => main.BookList.Books.Count == 3, ct);
            Assert.False(main.BookList.IsLibraryEmpty);
            window.Close();
        });
    }

    [Fact]
    public async Task ABackupWithLoans_IsCountedInThePreviewAndTheReport()
    {
        var ct = TestContext.Current.CancellationToken;
        var backup = CreateBackupFolder(includeLoans: true);
        var picker = Substitute.For<IFilePickerService>();
        picker.PickFolderAsync(Arg.Any<string>()).Returns(backup);

        await RunUi(async () =>
        {
            using var host = TestHost.Create(s => s.AddSingleton(picker));
            var (vm, window, _) = await OpenAsync(host);

            await Ui.ClickAsync(window.ButtonFor(vm.PickFolderCommand));
            SelectCollection(window, vm);
            var next = window.ButtonFor(vm.NextCommand);
            await Ui.ClickAsync(next);

            var preview = window.Find<ImportStep2View>();
            Assert.Equal("1", ValueBeside(preview, Resources.Import_Step2_Borrowers));
            Assert.Equal("1", ValueBeside(preview, Resources.Import_Step2_Loans));

            await Ui.ClickAsync(next);
            await Ui.ClickAsync(window.ButtonFor(vm.StartImportCommand));
            AssertChrome(window, Resources.Import_StepTitle_Complete, step: 5);
            await Ui.PumpUntil(() => vm.Step5.Result is not null, ct);

            var report = window.Find<ImportStep5View>();
            Assert.Equal("1", ValueBeside(report, Resources.Import_Step5_BorrowersAdded));
            Assert.Equal("0", ValueBeside(report, Resources.Import_Step5_BorrowersAlreadyPresent));
            Assert.Equal("1", ValueBeside(report, Resources.Import_Step5_LoansAdded));
            Assert.Equal("0", ValueBeside(report, Resources.Import_Step5_LoansAlreadyPresent));
            window.Close();
        });
    }

    [Fact]
    public async Task ACurrencySymbolNoOneHasAnswered_HoldsTheImport_UntilItIsChosen()
    {
        var ct = TestContext.Current.CancellationToken;
        var backup = CreateBackupFolder(includePrices: true);
        var picker = Substitute.For<IFilePickerService>();
        picker.PickFolderAsync(Arg.Any<string>()).Returns(backup);

        await RunUi(async () =>
        {
            using var host = TestHost.Create(s => s.AddSingleton(picker));
            var (vm, window, _) = await OpenAsync(host);
            await Ui.ClickAsync(window.ButtonFor(vm.PickFolderCommand));
            SelectCollection(window, vm);
            await Ui.ClickAsync(window.ButtonFor(vm.NextCommand));
            await Ui.ClickAsync(window.ButtonFor(vm.NextCommand));

            // SEK is written as a code and answers itself; ¥ is the user's to say, and the import waits for it.
            var confirm = window.Find<ImportStep3View>();
            var rows = confirm.Find<ItemsControl>("CurrencyChoices");
            Assert.True(rows.IsEffectivelyVisible);
            var boxes = rows.Descendants<CurrencyBox>().Select(box => box.Find<TextBox>()).ToList();
            Assert.Equal(2, boxes.Count);
            Assert.Equal("SEK", boxes[0].Text);
            Assert.Equal(string.Empty, boxes[1].Text ?? string.Empty);
            Assert.Contains(confirm.Descendants<TextBlock>(), t => t.IsEffectivelyVisible && t.Text == "¥");
            Assert.Contains(confirm.Descendants<TextBlock>(),
                t => t.IsEffectivelyVisible && t.Text == Resources.Import_Step3_CurrenciesUnanswered);
            var import = window.ButtonFor(vm.StartImportCommand);
            Assert.False(import.IsEffectivelyEnabled);

            // Typed, as in the editor: a part of a code answers nothing
            window.TypeInto(boxes[1], "jp");
            Assert.False(import.IsEffectivelyEnabled);
            window.TypeInto(boxes[1], "y");
            Assert.Equal("JPY", boxes[1].Text);
            Assert.True(import.IsEffectivelyEnabled);
            Assert.DoesNotContain(confirm.Descendants<TextBlock>(),
                t => t.IsEffectivelyVisible && t.Text == Resources.Import_Step3_CurrenciesUnanswered);

            await Ui.ClickAsync(import);
            await Ui.PumpUntil(() => vm.Step5.Result is not null, ct);
            await using var db = await host.Resolve<IDbContextFactory<BookDbContext>>().CreateDbContextAsync(ct);
            var alpha = await db.Books.SingleAsync(b => b.Title == "Imported Alpha", ct);
            Assert.Equal("JPY", alpha.ListPriceCurrency);
            var gamma = await db.Books.SingleAsync(b => b.Title == "No Isbn Gamma", ct);
            Assert.Equal("SEK", gamma.ListPriceCurrency);
            window.Close();
        });
    }

    [Fact]
    public async Task ThePreviewGrid_ShowsEveryCellWholeUnderItsHeader_AndItsColumnsResize()
    {
        var backup = CreateBackupFolder();
        var picker = Substitute.For<IFilePickerService>();
        picker.PickFolderAsync(Arg.Any<string>()).Returns(backup);

        await RunUi(async () =>
        {
            using var host = TestHost.Create(s => s.AddSingleton(picker));
            var (vm, window, _) = await OpenAsync(host);
            await Ui.ClickAsync(window.ButtonFor(vm.PickFolderCommand));
            SelectCollection(window, vm);
            await Ui.ClickAsync(window.ButtonFor(vm.NextCommand));

            var grid = window.Find<ImportStep2View>().Find<DataGrid>();
            Assert.True(grid.CanUserResizeColumns);

            // Headless glyphs are as wide as the font size, so whether a real ISBN fits cannot be measured here;
            // the cell's own inset can: its text starts under the header's and is cut by that inset on each side only.
            var headerInset = grid.Descendants<DataGridColumnHeader>()
                .Where(h => h.Content is string)
                .ToDictionary(h => (string)h.Content!, h => h.Descendants<TextBlock>().Single().TranslatePoint(default, h)!.Value.X);
            var rows = grid.Descendants<DataGridRow>().ToList();
            var cellTexts = grid.Columns
                .SelectMany(column => rows.Select(row => column.GetCellContent(row)).OfType<TextBlock>()
                    .Where(t => t.IsEffectivelyVisible && !string.IsNullOrEmpty(t.Text))
                    .Select(t => (Column: column, Text: t)))
                .ToList();
            Assert.Contains(cellTexts, c => c.Text.Text == AlphaIsbn);
            Assert.Contains(cellTexts, c => (string)c.Column.Header! == Resources.Import_Step2_Column_RowNumber);

            foreach (var (column, text) in cellTexts)
            {
                var inset = headerInset[(string)column.Header!];
                var cell = text.FindAncestorOfType<DataGridCell>()!;
                Assert.Equal(inset, text.TranslatePoint(default, cell)!.Value.X, 0.5);
                Assert.True(text.Bounds.Width >= column.ActualWidth - 2 * inset - 1.5,
                    $"'{text.Text}' in {column.Header} is shown in {text.Bounds.Width} of {column.ActualWidth}");
            }
            window.Close();
        });
    }

    [Fact]
    public async Task CancelOnFileSelect_ClosesWithoutTouchingTheDatabase()
    {
        var ct = TestContext.Current.CancellationToken;
        var backup = CreateBackupFolder();
        var picker = Substitute.For<IFilePickerService>();
        picker.PickFolderAsync(Arg.Any<string>()).Returns(backup);

        await RunUi(async () =>
        {
            using var host = TestHost.Create(s => s.AddSingleton(picker));
            var (vm, window, dialogResult) = await OpenAsync(host);

            await Ui.ClickAsync(window.ButtonFor(vm.PickFolderCommand));
            await Ui.ClickAsync(window.ButtonFor(vm.CancelCommand));
            Assert.False(dialogResult());

            var factory = host.Resolve<IDbContextFactory<BookDbContext>>();
            await using var db = await factory.CreateDbContextAsync(ct);
            Assert.Equal(0, await db.Books.CountAsync(ct));
        });
    }

    [Fact]
    public async Task FailedPreview_BouncesBackToFileSelect_WithTheInlineError()
    {
        var picker = Substitute.For<IFilePickerService>();
        picker.PickFileAsync(Arg.Any<string>(), Arg.Any<IReadOnlyList<string>>())
            .Returns(Path.Combine(TestTemp.Root, $"missing_{Guid.NewGuid():N}.zip"));

        await RunUi(async () =>
        {
            using var host = TestHost.Create(s => s.AddSingleton(picker));
            var (vm, window, _) = await OpenAsync(host);

            await Ui.ClickAsync(window.ButtonFor(vm.PickFileCommand)); // the zip browse button
            SelectCollection(window, vm);
            await Ui.ClickAsync(window.ButtonFor(vm.NextCommand));

            // The wizard returns to file select and shows what went wrong where the user can fix it.
            AssertChrome(window, Resources.Import_StepTitle_FileSelect, step: 1);
            Assert.False(vm.Step2.IsLoading);
            Assert.Equal(Resources.Import_Step1_PreviewFailed, vm.Step1.ErrorMessage);
            Assert.Contains(window.Find<ImportStep1View>().Descendants<TextBlock>(),
                t => t.IsVisible && t.Text == vm.Step1.ErrorMessage);
            window.Close();
        });
    }

    [Fact]
    public async Task BackupMissingTheCatalogMarker_SurfacesTheAnalysisNotice()
    {
        var backup = CreateBackupFolder(includeCatalogMarker: false);
        var picker = Substitute.For<IFilePickerService>();
        picker.PickFolderAsync(Arg.Any<string>()).Returns(backup);

        await RunUi(async () =>
        {
            using var host = TestHost.Create(s => s.AddSingleton(picker));
            var (vm, window, _) = await OpenAsync(host);

            await Ui.ClickAsync(window.ButtonFor(vm.PickFolderCommand));
            SelectCollection(window, vm);
            await Ui.ClickAsync(window.ButtonFor(vm.NextCommand));

            Assert.True(vm.Step2.HasWarnings);
            var expander = window.Find<ImportStep2View>().Find<Expander>();
            Assert.True(expander.IsVisible);
            Assert.Equal(string.Format(CountedText.Pick(1, Resources.Import_Step2_WarningsHeader_One, Resources.Import_Step2_WarningsHeader_Other), 1), expander.Header);

            expander.IsExpanded = true;
            Ui.Pump();
            Assert.Contains(expander.Descendants<TextBlock>(),
                t => t.IsVisible && t.Text is not null && t.Text.Contains("DBCATALOG40"));
            window.Close();
        });
    }

    [Fact]
    public async Task AnImportCancelledJustAfterItReportsItsBooks_CountsThemInTheReport()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var held = new HeldServiceCall();
        var importService = Substitute.For<IImportService>();
        importService.PreviewAsync(Arg.Any<string>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(new ImportPreview(
                TotalRecords: 5, RecordsWithIsbn: 5, RecordsWithoutIsbn: 0, RecordsWithCovers: 0, BorrowerCount: 0,
                LoanCount: 0, Warnings: [], SampleRows: []));
        // Reports and stops at once, with the UI thread held, so the report and the cancellation are queued back to back.
        importService.ImportAsync(Arg.Any<string>(), Arg.Any<int>(), Arg.Any<IProgress<ImportProgress>?>(),
                Arg.Any<IReadOnlyDictionary<string, string>?>(), Arg.Any<CancellationToken>())
            .Returns<ImportResult>(call =>
            {
                call.ArgAt<IProgress<ImportProgress>?>(2)!.Report(new ImportProgress(3, 5, "Third Book"));
                held.Returning();
                throw new OperationCanceledException();
            });

        await RunUi(async () =>
        {
            using var host = TestHost.Create(s => s.AddSingleton(importService));
            var (vm, window, _) = await OpenAsync(host);
            vm.Step1.FilePath = "backup.zip";
            SelectCollection(window, vm);
            await vm.NextCommand.ExecuteAsync(null);
            await vm.NextCommand.ExecuteAsync(null);

            await held.RunAsync(() => vm.StartImportCommand.ExecuteAsync(null), cancellationToken);
            Ui.Pump();

            Assert.True(vm.Step5.WasCancelled);
            Assert.Equal(3, vm.Step5.Imported);
            window.Close();
        });
    }

    // ─── Wizard plumbing ─────────────────────────────────────────────────────

    /// <summary>Opens the wizard the way <c>WindowService.ShowImportWizardAsync</c> does; the production
    /// <see cref="ViewLocator"/> goes on the window since the headless app skips the app-level registration.</summary>
    private static async Task<(ImportWizardViewModel Vm, ImportWizardWindow Window, Func<bool?> DialogResult)>
        OpenAsync(TestHost host)
    {
        var vm = host.Resolve<ImportWizardViewModel>();
        await vm.InitializeAsync();
        var window = new ImportWizardWindow { DataContext = vm };
        window.DataTemplates.Add(new ViewLocator(host.Services));
        bool? result = null;
        vm.CloseDialog = r => { result = r; window.Close(); };
        window.Show();
        Ui.Pump();
        return (vm, window, () => result);
    }

    /// <summary>The window chrome shows the step's title and the "step n of 5" indicator.</summary>
    private static void AssertChrome(ImportWizardWindow window, string title, int step, int of = 5)
    {
        Assert.Contains(window.Descendants<TextBlock>(), t => t.IsVisible && t.Text == title);
        var indicator = string.Format(Resources.Import_StepIndicator, step, of);
        Assert.Contains(window.Descendants<TextBlock>(), t => t.IsVisible && t.Text == indicator);
    }

    /// <summary>The text shown beside a label in the step's summary grid, as the user reads the pair.</summary>
    private static string? ValueBeside(Control step, string label)
    {
        var caption = step.Descendants<TextBlock>().Single(t => t.IsEffectivelyVisible && t.Text == label);
        var grid = (Grid)caption.Parent!;
        return grid.Children.OfType<TextBlock>()
            .Single(t => Grid.GetRow(t) == Grid.GetRow(caption) && Grid.GetColumn(t) == Grid.GetColumn(caption) + 1)
            .Text;
    }

    /// <summary>Picks the first available collection through the real ComboBox.</summary>
    private static void SelectCollection(ImportWizardWindow window, ImportWizardViewModel vm)
    {
        window.Find<ImportStep1View>().Find<ComboBox>().SelectedItem = vm.Step1.AvailableCollections[0];
        Ui.Pump();
    }

    // ─── Backup fixture ──────────────────────────────────────────────────────

    /// <summary>
    /// A minimal but real Readerware 4.x backup folder — UTF-16BE CSV files the production parser reads by header
    /// name: three books (one with an author and a cover, one whose ISBN collides with an existing book, one with
    /// no ISBN at all), the contributor lookup, one valid JPEG cover, and on request a borrower with one open loan.
    /// </summary>
    private string CreateBackupFolder(bool includeCatalogMarker = true, bool includeLoans = false, bool includePrices = false)
    {
        var dir = Path.Combine(TestTemp.Root, $"bookdb_rw_backup_{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        _tempDirs.Add(dir);

        if (includePrices)
            WriteUtf16Be(dir, "READERWARE",
                "ROWKEY,TITLE,AUTHOR,ISBN,LIST_PRICE,CURRENCY_SYMBOL",
                $"1,Imported Alpha,1,{AlphaIsbn},1500,¥",
                $"2,Imported Beta,1,{CollidingIsbn},,¥",
                "3,No Isbn Gamma,-1,,120.00,SEK",
                "4,Priced Delta,-1,,99.00,SEK");
        else
            WriteUtf16Be(dir, "READERWARE",
                "ROWKEY,TITLE,AUTHOR,ISBN",
                $"1,Imported Alpha,1,{AlphaIsbn}",
                $"2,Imported Beta,1,{CollidingIsbn}",
                "3,No Isbn Gamma,-1,");
        WriteUtf16Be(dir, "CONTRIBUTOR",
            "ROWKEY,NAME,SORT_NAME",
            "1,Jane Writer,\"Writer, Jane\"");
        WriteUtf16Be(dir, "FULL_IMAGES",
            "ROW_ID,IMAGE_INDEX,IMAGE_DATA",
            "1,0,ffd8ffe000104a46494600010100000100010000"); // minimal JPEG: SOI + JFIF APP0
        if (includeLoans)
        {
            WriteUtf16Be(dir, "BORROWER",
                "BRWR_ROWKEY,BRWR_FNAME,BRWR_LNAME",
                "1,Anna,Andersson");
            WriteUtf16Be(dir, "LOANS",
                "LN_ROWKEY,LN_ITEM_ROWKEY,LN_BRWR_ROWKEY,LN_OUT_DATE,LN_DUE_DATE,LN_IN_DATE",
                "1,1,1,2026-10-01,2026-10-15,");
        }
        if (includeCatalogMarker)
            File.WriteAllText(Path.Combine(dir, "DBCATALOG40"), "");
        return dir;
    }

    private static void WriteUtf16Be(string dir, string name, params string[] lines) =>
        File.WriteAllBytes(Path.Combine(dir, name), Encoding.BigEndianUnicode.GetBytes(string.Join("\r\n", lines)));
}
