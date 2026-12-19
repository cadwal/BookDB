using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using BookDB.Desktop.Books;
using BookDB.Desktop.Messages;
using BookDB.Desktop.UITests.Harness;
using BookDB.Desktop.Windows;
using BookDB.Logic.Books;
using BookDB.Logic.Lookups;
using BookDB.Models.Entities;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace BookDB.Desktop.UITests.Books;

/// <summary>
/// The detail pane keeps one edit form for every edit, so each edit refills the lists under combo boxes that already
/// exist. A second edit whose book shares its values with the first (most books share a format, a language, an
/// owner) must still show every one of them, on every tab, and saving it must keep them.
/// </summary>
public class DetailPaneLookupSelectionTests : HeadlessTest
{
    private const int LookupComboCount = 14;

    [Fact]
    public async Task ASecondEdit_ShowsAndKeepsTheValuesItSharesWithTheFirst()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var windowService = Substitute.For<IWindowService>();
        windowService.ShowUnsavedChangesDialogAsync(Arg.Any<string>()).Returns(UnsavedChangesResult.Discard);

        await RunUi(async () =>
        {
            using var host = TestHost.Create(s => s.AddSingleton(windowService).AddSingleton<IMessenger>(new WeakReferenceMessenger()));
            var lookups = host.Resolve<ILookupService>();
            var first = new Book
            {
                Title = "Book A",
                PublisherId = (await AnyAsync(lookups, () => new Publisher { Name = "Shared Publisher" }, cancellationToken)).PublisherId,
                FormatId = (await AnyAsync(lookups, () => new Format { Name = "Shared Format" }, cancellationToken)).FormatId,
                EditionId = (await AnyAsync(lookups, () => new Edition { Name = "Shared Edition" }, cancellationToken)).EditionId,
                LanguageId = (await AnyAsync(lookups, () => new Language { Name = "Shared Language" }, cancellationToken)).LanguageId,
                SeriesId = (await AnyAsync(lookups, () => new Series { Name = "Shared Series" }, cancellationToken)).SeriesId,
                RatingId = (await AnyAsync(lookups, () => new Rating { Name = "Shared Rating" }, cancellationToken)).RatingId,
                ConditionId = (await AnyAsync(lookups, () => new Condition { Name = "Shared Condition" }, cancellationToken)).ConditionId,
                StatusId = (await AnyAsync(lookups, () => new Status { Name = "Shared Status" }, cancellationToken)).StatusId,
                ReadingLevelId = (await AnyAsync(lookups, () => new ReadingLevel { Name = "Shared Level" }, cancellationToken)).ReadingLevelId,
                PurchasePlaceId = (await AnyAsync(lookups, () => new PurchasePlace { Name = "Shared Shop" }, cancellationToken)).PurchasePlaceId,
                SourceId = (await AnyAsync(lookups, () => new Source { Name = "Shared Source" }, cancellationToken)).SourceId,
                LocationId = (await AnyAsync(lookups, () => new BookDB.Models.Entities.Location { Name = "Shared Shelf" }, cancellationToken)).LocationId,
                OwnerId = (await AnyAsync(lookups, () => new Owner { Name = "Shared Owner" }, cancellationToken)).OwnerId,
            };
            first.CoverConditionId = first.ConditionId;
            var second = new Book { Title = "Book B" };
            CopyLookups(first, second);
            var books = host.Resolve<IBookService>();
            var bookA = await books.AddBookAsync(first, cancellationToken);
            var bookB = await books.AddBookAsync(second, cancellationToken);

            var detail = host.Resolve<BookDetailViewModel>();
            var detailView = new BookDetailView { DataContext = detail };
            var detailWindow = detailView.Host();
            var lists = new HashSet<object>(ReferenceEqualityComparer.Instance)
            {
                detail.Publishers, detail.Formats, detail.Editions, detail.Languages, detail.SeriesList, detail.Ratings,
                detail.Conditions, detail.Statuses, detail.ReadingLevels, detail.PurchasePlaces, detail.Sources,
                detail.Locations, detail.Owners,
            };

            // Every tab of the first edit is shown, as a user looking through the book would, so the second edit
            // finds every tab's combo boxes already made.
            await detail.LoadBookAsync(bookA.BookId);
            Ui.Pump();
            await Ui.ClickAsync(detailView.ButtonFor(detail.EnterEditModeCommand));
            Assert.Equal((LookupComboCount, 0), LookupCombos(detailView, lists));
            Assert.False(detail.HasUnsavedChanges);
            await Ui.ClickAsync(detailView.ButtonFor(detail.CancelEditCommand));
            Assert.False(detail.IsEditMode);

            await detail.LoadBookAsync(bookB.BookId);
            Ui.Pump();
            await Ui.ClickAsync(detailView.ButtonFor(detail.EnterEditModeCommand));
            Assert.Equal((LookupComboCount, 0), LookupCombos(detailView, lists));
            Assert.False(detail.HasUnsavedChanges);

            // A change in Manage Lookups during the edit refills lists under the open form too.
            var placeBefore = detail.PurchasePlaces.First();
            host.Resolve<IMessenger>().Send(new LookupsChangedMessage());
            await Ui.PumpUntil(() => !ReferenceEquals(detail.PurchasePlaces.FirstOrDefault(), placeBefore), cancellationToken);
            Ui.Pump();
            Assert.Equal((LookupComboCount, 0), LookupCombos(detailView, lists));
            Assert.False(detail.HasUnsavedChanges);

            detail.EditTitle = "Book B, edited";
            await Ui.ClickAsync(detailView.ButtonFor(detail.SaveCommand));
            Assert.False(detail.IsEditMode);
            var saved = await books.GetBookByIdAsync(bookB.BookId, cancellationToken);
            Assert.Equal("Book B, edited", saved!.Title);
            Assert.Equal(LookupIds(first), LookupIds(saved));

            detailWindow.Close();
        });
    }

    /// <summary>Shows each tab of the edit form in turn: the lookup combo boxes seen, and how many of them show none.</summary>
    private static (int Shown, int Blank) LookupCombos(BookDetailView view, HashSet<object> lists)
    {
        var form = view.Find<BookEditForm>();
        var tabs = form.Find<TabControl>();
        var shown = 0;
        var blank = 0;
        foreach (var tab in tabs.Items.OfType<TabItem>().ToList())
        {
            tabs.SelectedItem = tab;
            Ui.Pump();
            foreach (var combo in form.Descendants<ComboBox>()
                         .Where(c => c.IsEffectivelyVisible && c.ItemsSource is IEnumerable items && lists.Contains(items)))
            {
                shown++;
                if (combo.SelectedItem is null) blank++;
            }
        }
        tabs.SelectedIndex = 0;
        Ui.Pump();
        return (shown, blank);
    }

    private static void CopyLookups(Book from, Book to)
    {
        to.PublisherId = from.PublisherId;
        to.FormatId = from.FormatId;
        to.EditionId = from.EditionId;
        to.LanguageId = from.LanguageId;
        to.SeriesId = from.SeriesId;
        to.RatingId = from.RatingId;
        to.ConditionId = from.ConditionId;
        to.CoverConditionId = from.CoverConditionId;
        to.StatusId = from.StatusId;
        to.ReadingLevelId = from.ReadingLevelId;
        to.PurchasePlaceId = from.PurchasePlaceId;
        to.SourceId = from.SourceId;
        to.LocationId = from.LocationId;
        to.OwnerId = from.OwnerId;
    }

    private static int?[] LookupIds(Book book) =>
    [
        book.PublisherId, book.FormatId, book.EditionId, book.LanguageId, book.SeriesId, book.RatingId, book.ConditionId,
        book.CoverConditionId, book.StatusId, book.ReadingLevelId, book.PurchasePlaceId, book.SourceId, book.LocationId,
        book.OwnerId,
    ];

    private static async Task<T> AnyAsync<T>(ILookupService lookups, Func<T> make, CancellationToken cancellationToken) where T : class
        => (await lookups.GetAllAsync<T>(cancellationToken)).FirstOrDefault() ?? await lookups.AddAsync(make(), cancellationToken);
}
