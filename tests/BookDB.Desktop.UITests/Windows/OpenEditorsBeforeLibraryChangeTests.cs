using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Threading;
using BookDB.Data.DbContexts;
using BookDB.Desktop.Books;
using BookDB.Desktop.Cataloguing;
using BookDB.Desktop.Library;
using BookDB.Desktop.Localization;
using BookDB.Desktop.Lookups;
using BookDB.Desktop.Shell;
using BookDB.Desktop.UITests.Harness;
using BookDB.Desktop.Windows;
using BookDB.Logic.Books;
using BookDB.Logic.Cataloguing;
using BookDB.Logic.Lookups;
using BookDB.Models.Entities;
using BookDB.Models.Metadata;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace BookDB.Desktop.UITests.Windows;

/// <summary>
/// A book editor holds every field as it was read, and its save writes them all. One left open over a change to the
/// whole library would write the old values back, so the change closes the editors first, and an edit the user keeps
/// puts the change off.
/// </summary>
public class OpenEditorsBeforeLibraryChangeTests : HeadlessTest
{
    private const string Decomposed = "Fra\u030An";
    private const string Composed = "Fr\u00E5n";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task EditorsWithNothingUnsaved_AreClosed_AndTheChangeRuns()
    {
        await RunUi(async () =>
        {
            using var host = TestHost.Create();
            var (main, book) = await OpenAsync(host);
            await EditInThePanelAsync(main, book);
            await host.Resolve<IWindowService>().OpenFullDetailsWindowAsync(book);
            Ui.Pump();
            Assert.Equal(1, OpenEditors(main));

            await host.Resolve<MaintenanceViewModel>().NormalizeTextCommand.ExecuteAsync(null);
            Ui.Pump();

            Assert.Equal(0, OpenEditors(main));
            Assert.False(Panel(main).IsEditMode);
            Assert.Equal(Composed, (await StoredAsync(host, book)).Title);
            main.Close();
        });
    }

    /// <summary>The panel shows the book outside an edit: a change to the whole library reads it again, else an edit
    /// started from the copy shown would write the old values back.</summary>
    [Fact]
    public async Task AChangeToTheWholeLibrary_ReadsAgainTheBookThePanelShows()
    {
        await RunUi(async () =>
        {
            using var host = TestHost.Create();
            var (main, book) = await OpenAsync(host);
            await Panel(main).LoadBookAsync(book);
            Assert.Equal(Decomposed, Panel(main).CurrentBook!.Title);

            await host.Resolve<MaintenanceViewModel>().NormalizeTextCommand.ExecuteAsync(null);
            await Ui.PumpUntil(() => Panel(main).CurrentBook?.Title == Composed, Token);

            Assert.Equal(Composed, Panel(main).CurrentBook!.Title);
            main.Close();
        });
    }

    [Theory]
    [InlineData(UnsavedChangesResult.KeepEditing)]
    [InlineData(UnsavedChangesResult.Discard)]
    [InlineData(UnsavedChangesResult.Save)]
    public async Task AnUnsavedEditInFullDetails_IsAskedAbout_AndOneKeptPutsTheChangeOff(UnsavedChangesResult answer)
    {
        await RunUi(async () =>
        {
            var asked = Substitute.For<IWindowService>();
            asked.ShowUnsavedChangesDialogAsync(default!).ReturnsForAnyArgs(answer);
            FullDetailsWindowViewModel? fullDetails = null;
            using var host = TestHost.Create(services => services.AddTransient(serviceProvider =>
                fullDetails = ActivatorUtilities.CreateInstance<FullDetailsWindowViewModel>(serviceProvider, asked)));
            var (main, book) = await OpenAsync(host);
            await EditInThePanelAsync(main, book);
            await host.Resolve<IWindowService>().OpenFullDetailsWindowAsync(book);
            Dispatcher.UIThread.RunJobs(DispatcherPriority.ApplicationIdle);
            fullDetails!.EditComments = "Typed";
            Assert.True(fullDetails.HasUnsavedChanges);

            await host.Resolve<MaintenanceViewModel>().NormalizeTextCommand.ExecuteAsync(null);
            Ui.Pump();

            var kept = answer == UnsavedChangesResult.KeepEditing;
            Assert.Equal(kept ? 1 : 0, OpenEditors(main));
            Assert.Equal(kept, Panel(main).IsEditMode);
            var stored = await StoredAsync(host, book);
            Assert.Equal(kept ? Decomposed : Composed, stored.Title);
            Assert.Equal(answer == UnsavedChangesResult.Save ? "Typed" : null, stored.Comments);
            if (kept)
            {
                Assert.Equal("Typed", fullDetails.EditComments);
                fullDetails.HasUnsavedChanges = false;
            }
            host.Resolve<IWindowService>().CloseAllSecondaryWindows();
            main.Close();
        });
    }

    /// <summary>A closing dialog brings its owner to the front, so a question opened before the last one is gone ends
    /// up behind that owner, where nobody sees that the change waits for an answer.</summary>
    [Fact]
    public async Task UnsavedEditsInThePanelAndInFullDetails_AreAskedAboutOneAfterTheOther_EachOnceTheLastIsGone()
    {
        await RunUi(async () =>
        {
            FullDetailsWindowViewModel? fullDetails = null;
            using var host = TestHost.Create(services => services.AddTransient(serviceProvider =>
                fullDetails = ActivatorUtilities.CreateInstance<FullDetailsWindowViewModel>(serviceProvider)));
            var (main, book) = await OpenAsync(host);
            await EditInThePanelAsync(main, book);
            await host.Resolve<IWindowService>().OpenFullDetailsWindowAsync(book);
            Dispatcher.UIThread.RunJobs(DispatcherPriority.ApplicationIdle);
            Panel(main).EditComments = "Typed in the panel";
            fullDetails!.EditComments = "Typed in Full Details";
            Assert.True(Panel(main).HasUnsavedChanges);
            Assert.True(fullDetails.HasUnsavedChanges);
            var questions = new List<MessageDialog>();
            var othersStillOpen = new List<int>();
            using var listening = Window.WindowOpenedEvent.AddClassHandler<MessageDialog>((dialog, _) =>
            {
                othersStillOpen.Add(questions.Count(question => question.IsVisible));
                questions.Add(dialog);
            });

            var change = host.Resolve<MaintenanceViewModel>().NormalizeTextCommand.ExecuteAsync(null);
            for (var asked = 1; asked <= 2; asked++)
            {
                await Ui.PumpUntil(() => questions.Count == asked, Token);
                Ui.Pump();
                var viewModel = (MessageDialogViewModel)questions[^1].DataContext!;
                viewModel.Buttons.Single(button => button.Text == Resources.Common_Discard).Command.Execute(null);
            }
            await change;
            Ui.Pump();

            Assert.Equal([0, 0], othersStillOpen);
            Assert.Equal(0, OpenEditors(main));
            var stored = await StoredAsync(host, book);
            Assert.Equal(Composed, stored.Title);
            Assert.Null(stored.Comments);
            main.Close();
        });
    }

    [Fact]
    public async Task AMerge_ClosesTheEditorThatNamesThePersonMergedAway()
    {
        await RunUi(async () =>
        {
            using var host = TestHost.Create();
            var (main, _) = await OpenAsync(host);
            await SeedData.AddBookAsync(host, "Emma", ["Jane Austen"], Token);
            var other = await SeedData.AddBookAsync(host, "Persuasion", ["Jane Austin"], Token);
            await host.Resolve<IWindowService>().OpenFullDetailsWindowAsync(other.BookId);
            Ui.Pump();
            Assert.Equal(1, OpenEditors(main));
            var manageLookups = host.Resolve<ManageLookupsViewModel>();
            await manageLookups.InitializeAsync(null);
            var tab = manageLookups.PersonTab;
            var pair = Assert.Single(tab.Cleanup.SuspectedDuplicates);
            tab.SelectDuplicatePairCommand.Execute(pair);
            await tab.SetAsCanonicalCommand.ExecuteAsync(pair.Left.DisplayName == "Jane Austen" ? "source" : "target");

            await tab.ConfirmMergeCommand.ExecuteAsync(null);
            Ui.Pump();

            Assert.Equal(0, OpenEditors(main));
            Assert.DoesNotContain(tab.Persons, person => person.DisplayName == "Jane Austin");
            main.Close();
        });
    }

    public enum BookChange { BulkEdit, MoveToCollection, ReviewedSave }

    [Theory]
    [InlineData(BookChange.BulkEdit)]
    [InlineData(BookChange.MoveToCollection)]
    [InlineData(BookChange.ReviewedSave)]
    public async Task AChangeToSomeBooks_ClosesTheirEditorsFirst(BookChange change)
    {
        await RunUi(async () =>
        {
            using var host = TestHost.Create();
            var (main, book) = await OpenAsync(host);
            await EditInThePanelAsync(main, book);
            await host.Resolve<IWindowService>().OpenFullDetailsWindowAsync(book);
            Ui.Pump();
            Assert.Equal(1, OpenEditors(main));

            var changed = await ChangeAsync(host, main, change, book);
            Ui.Pump();

            Assert.Equal(0, OpenEditors(main));
            Assert.False(Panel(main).IsEditMode);
            Assert.True(changed(await StoredAsync(host, book)));
            main.Close();
        });
    }

    /// <summary>Makes the change to the one book; returns what tells it was stored.</summary>
    private static async Task<System.Func<Book, bool>> ChangeAsync(TestHost host, MainWindow main, BookChange change, int bookId)
    {
        switch (change)
        {
            case BookChange.BulkEdit:
            {
                var status = new Status { Name = "Lent" };
                await using (var db = await host.Resolve<IDbContextFactory<BookDbContext>>().CreateDbContextAsync(Token))
                {
                    db.Statuses.Add(status);
                    await db.SaveChangesAsync(Token);
                }
                var bulkEdit = host.Resolve<BulkEditViewModel>();
                await bulkEdit.InitializeAsync([bookId]);
                bulkEdit.SelectedField = bulkEdit.EditableFields.Single(option => option.Field == BulkEditField.Status);
                Ui.Pump();
                await Ui.PumpUntil(() => bulkEdit.Values.Count > 0, Token);
                bulkEdit.SelectedValue = bulkEdit.Values.Single(value => value.Id == status.StatusId);
                await bulkEdit.ApplyCommand.ExecuteAsync(null);
                return stored => stored.StatusId == status.StatusId;
            }
            case BookChange.MoveToCollection:
            {
                var collection = new Collection { Name = "Attic" };
                await using (var db = await host.Resolve<IDbContextFactory<BookDbContext>>().CreateDbContextAsync(Token))
                {
                    db.Collections.Add(collection);
                    await db.SaveChangesAsync(Token);
                }
                var list = ((MainWindowViewModel)main.DataContext!).BookList;
                list.UpdateSelectedBooks(list.Books.Where(row => row.BookId == bookId).ToList());
                await list.MoveToCollectionCommand.ExecuteAsync(collection.CollectionId);
                return stored => stored.CollectionId == collection.CollectionId;
            }
            default:
            {
                var review = new MergeReviewViewModel(
                    sources:
                    [
                        new BookMetadata(Title: "Reviewed", Subtitle: null, Authors: [], Publisher: null, PubDate: null,
                            Language: null, Isbn: null, Pages: null, Description: null, CoverImageUrl: null, Series: null,
                            SeriesNumber: null, SourceName: "GoogleBooks"),
                    ],
                    currentBook: null,
                    coverOptions: [],
                    bookMetadataService: host.Resolve<IBookMetadataService>(),
                    messenger: host.Resolve<IMessenger>(),
                    existingBookId: bookId,
                    collectionId: null,
                    closeDialog: _ => { },
                    windowService: host.Resolve<IWindowService>(),
                    bookService: host.Resolve<IBookService>(),
                    lookupService: host.Resolve<ILookupService>());
                await review.InitializeAsync();
                await review.SaveCommand.ExecuteAsync(null);
                return stored => stored.Title == "Reviewed";
            }
        }
    }

    private static async Task<(MainWindow Main, int BookId)> OpenAsync(TestHost host)
    {
        var bookId = (await SeedData.AddBookAsync(host, "placeholder", Token)).BookId;
        // Past the context's own composing, as an older version stored it.
        await using (var db = await host.Resolve<IDbContextFactory<BookDbContext>>().CreateDbContextAsync(Token))
            await db.Books.Where(book => book.BookId == bookId).ExecuteUpdateAsync(set => set.SetProperty(book => book.Title, Decomposed), Token);
        var main = host.Resolve<MainWindow>();
        await ((MainWindowViewModel)main.DataContext!).InitializeAsync(Token);
        main.Show();
        Ui.Pump();
        return (main, bookId);
    }

    private static async Task<Book> StoredAsync(TestHost host, int bookId)
    {
        await using var db = await host.Resolve<IDbContextFactory<BookDbContext>>().CreateDbContextAsync(Token);
        return await db.Books.SingleAsync(book => book.BookId == bookId, Token);
    }

    private static int OpenEditors(MainWindow main) =>
        ((MainWindowViewModel)main.DataContext!).OpenWindowEntries
            .Count(entry => entry is { IsSeparator: false, Category: WindowCategory.BookEdit } && entry.ActivateCommand.CanExecute(null));

    private static BookDetailViewModel Panel(MainWindow main) => ((MainWindowViewModel)main.DataContext!).BookDetail;

    private static async Task EditInThePanelAsync(MainWindow main, int bookId)
    {
        await Panel(main).LoadBookAsync(bookId);
        await Panel(main).EnterEditModeCommand.ExecuteAsync(null);
        Ui.Pump();
        Panel(main).HasUnsavedChanges = false;
    }
}
