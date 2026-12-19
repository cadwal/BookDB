using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using BookDB.Data.Interfaces;
using BookDB.Desktop.Books;
using BookDB.Desktop.Cataloguing;
using BookDB.Desktop.Library;
using BookDB.Desktop.Localization;
using BookDB.Desktop.Messages;
using BookDB.Desktop.Windows;
using BookDB.Logic.Books;
using BookDB.Logic.Library;
using BookDB.Logic.Lookups;
using BookDB.Models.Entities;
using BookDB.Models.Interfaces;
using CommunityToolkit.Mvvm.Messaging;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace BookDB.Desktop.Tests.Books;

/// <summary>
/// The book editor when a read or a write goes wrong: it opens only with all it needs to save the book whole, a failed
/// save changes nothing that is shown as saved, and an answer that comes late does not replace a newer one.
/// </summary>
public sealed class BookEditorFailureTests
{
    private const int BookId = 70_007;

    private readonly IBookService _books = BookEditCategoryTests.BuildBookService();
    private readonly IBookImageService _images = Substitute.For<IBookImageService>();
    private readonly ILookupService _lookups = BookEditCategoryTests.BuildLookupService();
    private readonly IWindowService _windows = Substitute.For<IWindowService>();
    private readonly Book _stored = new()
    {
        BookId = BookId, Title = "Original", Subtitle = "Stored", PublisherId = 3, Barcode = "123", UserNumber = "4", Issn = "5",
        Publisher = new Publisher { PublisherId = 3, Name = "Norstedts" },
    };

    public BookEditorFailureTests()
    {
        _books.GetBookByIdAsync(BookId, Arg.Any<CancellationToken>()).Returns(_stored);
        _images.GetBookImagesAsync(Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns([]);
        _windows.ShowUnsavedChangesDialogAsync(Arg.Any<string>()).Returns(UnsavedChangesResult.Discard);
    }

    private FullDetailsWindowViewModel FullDetails(IRemoteWriteGuard? writeGuard = null) => new(
        _books, _images, _lookups, Substitute.For<IFilePickerService>(), new WeakReferenceMessenger(), _windows,
        writeGuard ?? new Helpers.PassThroughWriteGuard(), Substitute.For<IHttpClientFactory>(), Substitute.For<ILoanService>(),
        Substitute.For<IConnectionHealthMonitor>(), Substitute.For<IConnectionFailureClassifier>(),
        Substitute.For<IDefaultCurrencyService>());

    private BookDetailViewModel DetailPanel() => new(
        new WeakReferenceMessenger(), _books, _images, _lookups, _windows, Substitute.For<IFilePickerService>(),
        new Helpers.PassThroughWriteGuard(), Substitute.For<IHttpClientFactory>(), Substitute.For<ILoanService>(),
        Substitute.For<IConnectionHealthMonitor>(), Substitute.For<IConnectionFailureClassifier>(),
        Substitute.For<IRecatalogFlowService>(), Substitute.For<IDefaultCurrencyService>());

    private async Task<FullDetailsWindowViewModel> OpenFullDetailsAsync(IRemoteWriteGuard? writeGuard = null)
    {
        var viewModel = FullDetails(writeGuard);
        Assert.True(await viewModel.LoadBookAsync(BookId));
        return viewModel;
    }

    private void FailToWrite() => _books.UpdateBookAsync(Arg.Any<Book>(), Arg.Any<CancellationToken>())
        .ThrowsAsync(new InvalidOperationException("disk full"));

    [Fact]
    public async Task WithTheCategoriesUnreadable_NeitherEditorOpens()
    {
        _lookups.GetAllAsync<Category>(Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("unreadable"));
        var panel = DetailPanel();
        await panel.LoadBookAsync(BookId);

        await panel.EnterEditModeCommand.ExecuteAsync(null);

        Assert.False(panel.IsEditMode);
        Assert.False(await FullDetails().LoadBookAsync(BookId));
    }

    [Fact]
    public async Task DiscardingAfterAFailedSave_GoesBackToTheStoredBook()
    {
        FailToWrite();
        var panel = DetailPanel();
        await panel.LoadBookAsync(BookId);
        await panel.EnterEditModeCommand.ExecuteAsync(null);
        panel.EditSubtitle = "Never saved";
        await panel.SaveCommand.ExecuteAsync(null);
        Assert.True(panel.HasUnsavedChanges);

        await panel.CancelEditCommand.ExecuteAsync(null);

        Assert.False(panel.IsEditMode);
        Assert.Equal("Stored", panel.CurrentBook!.Subtitle);
        Assert.Equal("Stored", panel.EditSubtitle);
        Assert.Equal("Norstedts", panel.PublisherDisplay);
    }

    [Fact]
    public async Task ASavedBookThatCannotBeReadAgain_IsStillSaved_AndTheListIsTold()
    {
        var viewModel = await OpenFullDetailsAsync();
        var told = new List<int>();
        var listener = new object();
        WeakReferenceMessenger.Default.Register<object, BookSavedMessage>(listener, (_, message) =>
        {
            if (message.Value == BookId) told.Add(message.Value);
        });
        viewModel.EditSubtitle = "Saved";
        _books.GetBookByIdAsync(BookId, Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("unreadable"));

        await viewModel.SaveCommand.ExecuteAsync(null);

        WeakReferenceMessenger.Default.UnregisterAll(listener);
        Assert.False(viewModel.HasUnsavedChanges);
        Assert.Equal([BookId], told);
        Assert.Empty(_windows.ReceivedCalls());
    }

    [Fact]
    public async Task AnOlderLoadThatAnswersLast_DoesNotReplaceTheSelectedBook()
    {
        var slow = new TaskCompletionSource<Book?>();
        _books.GetBookByIdAsync(1, Arg.Any<CancellationToken>()).Returns(slow.Task);
        var panel = DetailPanel();

        var older = panel.LoadBookAsync(1);
        await panel.LoadBookAsync(BookId);
        slow.SetResult(new Book { BookId = 1, Title = "Older" });
        await older;

        Assert.Equal(BookId, panel.CurrentBook!.BookId);
    }

    [Fact]
    public async Task ABookThatCannotBeRead_LeavesNoOtherBookInThePanel()
    {
        _books.GetBookByIdAsync(1, Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("unreadable"));
        var panel = DetailPanel();
        await panel.LoadBookAsync(BookId);

        await panel.LoadBookAsync(1);

        Assert.Null(panel.CurrentBook);
    }

    [Theory]
    [InlineData("01", "01")]
    [InlineData("(2)", "(2)")]
    [InlineData("1,000", "1,000")]
    [InlineData("99999999999", "99999999999")]
    [InlineData("1.5", "1.5")]
    [InlineData("5.0", "5")]
    public async Task ASeriesNumber_IsKeptAsWritten_LessATrailingZeroDecimal(string stored, string saved)
    {
        _stored.SeriesNumber = stored;
        var viewModel = await OpenFullDetailsAsync();
        viewModel.EditSubtitle = "Edited";

        await viewModel.SaveCommand.ExecuteAsync(null);

        await _books.Received(1).UpdateBookAsync(
            Arg.Is<Book>(book => book.SeriesNumber == saved), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AnEmptiedIdentifier_IsSavedAsNone()
    {
        var viewModel = await OpenFullDetailsAsync();
        viewModel.Barcode = viewModel.UserNumber = viewModel.Issn = string.Empty;

        await viewModel.SaveCommand.ExecuteAsync(null);

        await _books.Received(1).UpdateBookAsync(
            Arg.Is<Book>(book => book.Barcode == null && book.UserNumber == null && book.Issn == null), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task TwoImagesOfOneType_StopTheSaveBeforeAnythingIsWritten()
    {
        _images.GetBookImagesAsync(BookId, Arg.Any<CancellationToken>()).Returns(
        [
            new BookImage { BookImageId = 1, BookId = BookId, BookImageTypeId = BookImageTypeId.FrontCover },
            new BookImage { BookImageId = 2, BookId = BookId, BookImageTypeId = BookImageTypeId.Spine },
        ]);
        var viewModel = await OpenFullDetailsAsync();
        viewModel.EditSubtitle = "Edited";
        viewModel.ImageEditor.ImageItems.Single(item => item.BookImageId == 2).SelectedTypeId = BookImageTypeId.FrontCover;

        await viewModel.SaveCommand.ExecuteAsync(null);

        Assert.True(viewModel.HasUnsavedChanges);
        await _books.DidNotReceive().UpdateBookAsync(Arg.Any<Book>(), Arg.Any<CancellationToken>());
        await _windows.Received(1).ShowEditorMessageAsync(
            viewModel, string.Format(Resources.BookEdit_SaveRefused_ImageTypes, Resources.BookImageType_Cover));
    }

    [Fact]
    public async Task ImagesThatCannotBeWritten_AreToldApartFromTheBook()
    {
        _images.GetBookImagesAsync(BookId, Arg.Any<CancellationToken>()).Returns(
            [new BookImage { BookImageId = 1, BookId = BookId, BookImageTypeId = BookImageTypeId.FrontCover }]);
        var viewModel = await OpenFullDetailsAsync();
        viewModel.EditSubtitle = "Edited";
        await viewModel.ImageEditor.RemoveManageItemCommand.ExecuteAsync(viewModel.ImageEditor.ImageItems.Single());
        _images.RemoveBookImageByIdAsync(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("disk full"));

        await viewModel.SaveCommand.ExecuteAsync(null);

        Assert.True(viewModel.HasUnsavedChanges);
        await _windows.Received(1).ShowEditorMessageAsync(viewModel, Resources.BookEdit_SaveFailed_Images);
    }

    /// <summary>The book's columns were written: a discard shows them, and the next save starts from them.</summary>
    [Fact]
    public async Task ABookWrittenWithoutItsImages_IsReadAgain()
    {
        _images.GetBookImagesAsync(BookId, Arg.Any<CancellationToken>()).Returns(
            [new BookImage { BookImageId = 1, BookId = BookId, BookImageTypeId = BookImageTypeId.FrontCover }]);
        Book? written = null;
        _books.UpdateBookAsync(Arg.Do<Book>(book => written = book), Arg.Any<CancellationToken>()).Returns(Task.CompletedTask);
        _books.GetBookByIdAsync(BookId, Arg.Any<CancellationToken>()).Returns(_ => written ?? _stored);
        var viewModel = await OpenFullDetailsAsync();
        viewModel.EditSubtitle = "Edited";
        await viewModel.ImageEditor.RemoveManageItemCommand.ExecuteAsync(viewModel.ImageEditor.ImageItems.Single());
        _images.RemoveBookImageByIdAsync(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("disk full"));
        await viewModel.SaveCommand.ExecuteAsync(null);

        Assert.True(await viewModel.ConfirmCloseAsync());

        Assert.Equal("Edited", viewModel.CurrentBook!.Subtitle);
        Assert.Equal("Edited", viewModel.EditSubtitle);
    }

    /// <summary>The columns commit before the credits are written: a discard shows them, and the next save starts from them.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ABookWhoseColumnsWereWritten_IsReadAgain(bool discardedOnTheLoss)
    {
        Book? written = null;
        _books.UpdateBookAsync(Arg.Do<Book>(book => written = book), Arg.Any<CancellationToken>()).Returns(Task.CompletedTask);
        _books.GetBookByIdAsync(BookId, Arg.Any<CancellationToken>()).Returns(_ => written ?? _stored);
        _books.UpdateBookContributorsAsync(BookId, Arg.Any<IReadOnlyList<ContributorEntry>>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("connection lost"));
        var viewModel = await OpenFullDetailsAsync(discardedOnTheLoss ? new DiscardingWriteGuard() : null);
        viewModel.EditSubtitle = "Edited";
        await viewModel.SaveCommand.ExecuteAsync(null);

        if (!discardedOnTheLoss)
        {
            await _windows.Received(1).ShowEditorMessageAsync(viewModel, Resources.BookEdit_SaveFailed_Partial);
            Assert.True(await viewModel.ConfirmCloseAsync());
        }

        Assert.Equal("Edited", viewModel.CurrentBook!.Subtitle);
        Assert.Equal("Edited", viewModel.EditSubtitle);
        Assert.False(viewModel.HasUnsavedChanges);
    }

    /// <summary>A discard after the columns committed, with the library still out of reach: the book shown cannot be
    /// read again, so the form keeps the edits for the next save rather than showing what the library no longer holds.</summary>
    [Fact]
    public async Task ADiscardWhoseBookCannotBeReadAgain_KeepsTheEdits()
    {
        Book? written = null;
        _books.UpdateBookAsync(Arg.Do<Book>(book => written = book), Arg.Any<CancellationToken>()).Returns(Task.CompletedTask);
        _books.GetBookByIdAsync(BookId, Arg.Any<CancellationToken>())
            .Returns(_ => written is null ? _stored : throw new InvalidOperationException("connection lost"));
        _books.UpdateBookContributorsAsync(BookId, Arg.Any<IReadOnlyList<ContributorEntry>>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("connection lost"));
        var viewModel = await OpenFullDetailsAsync(new DiscardingWriteGuard());
        viewModel.EditSubtitle = "Edited";

        await viewModel.SaveCommand.ExecuteAsync(null);

        Assert.Equal("Edited", viewModel.EditSubtitle);
        Assert.True(viewModel.HasUnsavedChanges);
        await _windows.Received(1).ShowEditorMessageAsync(viewModel, Resources.BookEdit_SaveFailed_Partial);
    }

    /// <summary>A book written in part and not read again: the panel's discard reads it first, keeping the edits while
    /// it cannot. The list is told at the write, once.</summary>
    [Fact]
    public async Task DiscardingInThePanel_AfterAPartialSaveNotReadAgain_ReadsTheBookFirst()
    {
        Book? written = null;
        var readable = true;
        _books.UpdateBookAsync(Arg.Do<Book>(book => written = book), Arg.Any<CancellationToken>()).Returns(Task.CompletedTask);
        _books.GetBookByIdAsync(BookId, Arg.Any<CancellationToken>())
            .Returns(_ => readable ? written ?? _stored : throw new InvalidOperationException("connection lost"));
        _books.UpdateBookContributorsAsync(BookId, Arg.Any<IReadOnlyList<ContributorEntry>>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("disk full"));
        var saved = 0;
        var recipient = new object();
        WeakReferenceMessenger.Default.Register<BookSavedMessage>(recipient, (_, message) =>
        {
            if (message.Value == BookId) saved++;
        });
        try
        {
            var panel = DetailPanel();
            await panel.LoadBookAsync(BookId);
            await panel.EnterEditModeCommand.ExecuteAsync(null);
            panel.EditSubtitle = "Edited";
            readable = false;
            await panel.SaveCommand.ExecuteAsync(null);

            await panel.CancelEditCommand.ExecuteAsync(null);

            Assert.True(panel.IsEditMode);
            Assert.True(panel.HasUnsavedChanges);
            Assert.Equal("Edited", panel.EditSubtitle);
            await _windows.Received(2).ShowEditorMessageAsync(panel, Resources.BookEdit_SaveFailed_Partial);
            Assert.Equal(1, saved);

            readable = true;
            await panel.CancelEditCommand.ExecuteAsync(null);

            Assert.False(panel.IsEditMode);
            Assert.Equal("Edited", panel.CurrentBook!.Subtitle);
            Assert.Equal("Edited", panel.EditSubtitle);
            Assert.Equal(1, saved);
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(recipient);
        }
    }

    /// <summary>Reads that succeed until a write, then fail until the book is gone; credits that cannot be written.</summary>
    private Action UnreadableAfterAPartialWrite()
    {
        Book? written = null;
        var gone = false;
        _books.UpdateBookAsync(Arg.Do<Book>(book => written = book), Arg.Any<CancellationToken>()).Returns(Task.CompletedTask);
        _books.GetBookByIdAsync(BookId, Arg.Any<CancellationToken>())
            .Returns(_ => written is null ? _stored : gone ? null : throw new InvalidOperationException("connection lost"));
        _books.UpdateBookContributorsAsync(BookId, Arg.Any<IReadOnlyList<ContributorEntry>>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("disk full"));
        return () => gone = true;
    }

    private async Task<BookDetailViewModel> PanelEditedAndSavedInPartAsync()
    {
        var panel = DetailPanel();
        await panel.LoadBookAsync(BookId);
        await panel.EnterEditModeCommand.ExecuteAsync(null);
        panel.EditSubtitle = "Edited";
        await panel.SaveCommand.ExecuteAsync(null);
        return panel;
    }

    /// <summary>Full Details closed with Discard after a partial save it could not read: the panel and the list, showing
    /// the same book, were told at the write, so they read it rather than keep the copy from before it.</summary>
    [Fact]
    public async Task APartialSaveNotReadAgain_IsToldAtTheWrite()
    {
        UnreadableAfterAPartialWrite();
        var told = 0;
        var recipient = new object();
        WeakReferenceMessenger.Default.Register<BookSavedMessage>(recipient, (_, message) =>
        {
            if (message.Value == BookId) told++;
        });
        try
        {
            var viewModel = await OpenFullDetailsAsync();
            viewModel.EditSubtitle = "Edited";
            await viewModel.SaveCommand.ExecuteAsync(null);

            Assert.True(await viewModel.ConfirmCloseAsync());

            Assert.Equal(1, told);
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(recipient);
        }
    }

    /// <summary>A change to the library drops the panel's edit without asking. After a partial save not read again, the
    /// book is read first: the panel shows it, or, while it cannot be read, none, never the copy from before the write.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AnEditDroppedWithoutAsking_AfterAPartialSaveNotReadAgain_ShowsNoOlderBook(bool readable)
    {
        var canRead = false;
        Book? written = null;
        _books.UpdateBookAsync(Arg.Do<Book>(book => written = book), Arg.Any<CancellationToken>()).Returns(Task.CompletedTask);
        _books.GetBookByIdAsync(BookId, Arg.Any<CancellationToken>())
            .Returns(_ => written is null ? _stored : canRead ? written : throw new InvalidOperationException("connection lost"));
        _books.UpdateBookContributorsAsync(BookId, Arg.Any<IReadOnlyList<ContributorEntry>>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("disk full"));
        var panel = await PanelEditedAndSavedInPartAsync();
        canRead = readable;

        await panel.DiscardEditAsync();

        Assert.False(panel.IsEditMode);
        Assert.False(panel.HasUnsavedChanges);
        Assert.Equal(readable ? "Edited" : null, panel.CurrentBook?.Subtitle);
    }

    /// <summary>A discard whose read finds the book gone, deleted elsewhere: the panel shows none, Full Details closes.</summary>
    [Fact]
    public async Task ADiscardThatFindsTheBookGone_LetsGoOfIt()
    {
        var deleteTheBook = UnreadableAfterAPartialWrite();
        var viewModel = await OpenFullDetailsAsync();
        var closed = false;
        viewModel.CloseWindow = () => closed = true;
        var panel = await PanelEditedAndSavedInPartAsync();
        viewModel.EditSubtitle = "Edited";
        await viewModel.SaveCommand.ExecuteAsync(null);
        Assert.False(closed);
        deleteTheBook();

        await panel.CancelEditCommand.ExecuteAsync(null);
        await viewModel.CancelEditCommand.ExecuteAsync(null);

        Assert.Null(panel.CurrentBook);
        Assert.False(panel.IsEditMode);
        Assert.True(closed);
        Assert.False(viewModel.HasUnsavedChanges);
    }

    /// <summary>A save that wrote everything after a partial one: a discard that cannot read the book then does not
    /// repeat the partial save's message, and the window goes rather than show the copy from before the writes.</summary>
    [Fact]
    public async Task AWholeSaveAfterAPartialOne_IsNotToldAsPartialAgain()
    {
        UnreadableAfterAPartialWrite();
        var viewModel = await OpenFullDetailsAsync();
        var closed = false;
        viewModel.CloseWindow = () => closed = true;
        viewModel.EditSubtitle = "Edited";
        await viewModel.SaveCommand.ExecuteAsync(null);
        _books.UpdateBookContributorsAsync(BookId, Arg.Any<IReadOnlyList<ContributorEntry>>(), Arg.Any<CancellationToken>())
            .Returns(Task.CompletedTask);
        await viewModel.SaveCommand.ExecuteAsync(null);
        Assert.False(viewModel.HasUnsavedChanges);
        viewModel.EditSubtitle = "Edited again";

        await viewModel.CancelEditCommand.ExecuteAsync(null);

        await _windows.Received(1).ShowEditorMessageAsync(viewModel, Resources.BookEdit_SaveFailed_Partial);
        Assert.True(closed);
    }

    /// <summary>The panel shows the book as it was read, which a write since may have left behind: an edit starts from the
    /// library's book, since a save writes every column of the copy it starts from.</summary>
    [Fact]
    public async Task AnEdit_StartsFromTheLibrarysBook()
    {
        var panel = DetailPanel();
        await panel.LoadBookAsync(BookId);
        _books.GetBookByIdAsync(BookId, Arg.Any<CancellationToken>()).Returns(new Book { BookId = BookId, Title = "Original", Subtitle = "Changed elsewhere" });

        await panel.EnterEditModeCommand.ExecuteAsync(null);

        Assert.True(panel.IsEditMode);
        Assert.Equal("Changed elsewhere", panel.EditSubtitle);
        Assert.Equal("Changed elsewhere", panel.CurrentBook!.Subtitle);
    }

    [Fact]
    public async Task AnEditWhoseBookCannotBeRead_DoesNotOpen()
    {
        var panel = DetailPanel();
        await panel.LoadBookAsync(BookId);
        _books.GetBookByIdAsync(BookId, Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("unreadable"));

        await panel.EnterEditModeCommand.ExecuteAsync(null);

        Assert.False(panel.IsEditMode);
        await _windows.Received(1).ShowEditorMessageAsync(panel, Resources.BookEdit_OpenFailed);
    }

    /// <summary>A discard on a lost connection after the book but not its images was written, with the book unread.</summary>
    [Fact]
    public async Task ADiscardAfterTheBookButNotItsImages_WithTheBookUnread_SaysTheImagesWereNotSaved()
    {
        _images.GetBookImagesAsync(BookId, Arg.Any<CancellationToken>()).Returns(
            [new BookImage { BookImageId = 1, BookId = BookId, BookImageTypeId = BookImageTypeId.FrontCover }]);
        Book? written = null;
        _books.UpdateBookAsync(Arg.Do<Book>(book => written = book), Arg.Any<CancellationToken>()).Returns(Task.CompletedTask);
        _books.GetBookByIdAsync(BookId, Arg.Any<CancellationToken>())
            .Returns(_ => written is null ? _stored : throw new InvalidOperationException("connection lost"));
        var viewModel = await OpenFullDetailsAsync(new DiscardingWriteGuard());
        viewModel.EditSubtitle = "Edited";
        await viewModel.ImageEditor.RemoveManageItemCommand.ExecuteAsync(viewModel.ImageEditor.ImageItems.Single());
        _images.RemoveBookImageByIdAsync(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("connection lost"));

        await viewModel.SaveCommand.ExecuteAsync(null);

        Assert.Equal("Edited", viewModel.EditSubtitle);
        Assert.True(viewModel.HasUnsavedChanges);
        await _windows.Received(1).ShowEditorMessageAsync(viewModel, Resources.BookEdit_SaveFailed_Images);
    }

    /// <summary>The user answers a lost connection with Discard.</summary>
    private sealed class DiscardingWriteGuard : IRemoteWriteGuard
    {
        public async Task<WriteResult> ExecuteAsync(Func<CancellationToken, Task> write, CancellationToken cancellationToken = default)
        {
            try
            {
                await write(cancellationToken);
                return WriteResult.Saved;
            }
            catch (InvalidOperationException)
            {
                return WriteResult.Discarded;
            }
        }
    }

    [Fact]
    public async Task DiscardingInFullDetails_WithTheImagesUnreadable_StillCloses()
    {
        _images.GetBookImagesAsync(BookId, Arg.Any<CancellationToken>()).Returns(
            [new BookImage { BookImageId = 1, BookId = BookId, BookImageTypeId = BookImageTypeId.FrontCover }]);
        var viewModel = await OpenFullDetailsAsync();
        viewModel.EditSubtitle = "Never saved";
        _images.GetBookImageBytesAsync(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("server gone"));

        Assert.True(await viewModel.ConfirmCloseAsync());

        Assert.False(viewModel.HasUnsavedChanges);
        Assert.Equal("Stored", viewModel.EditSubtitle);
    }

    /// <summary>The other book's read would land in the edit and end it, dropping what was typed meanwhile.</summary>
    [Fact]
    public async Task EditPressedAsAnotherBookIsSelected_OpensNoEditOnTheBookLeft()
    {
        var lists = new TaskCompletionSource<IReadOnlyList<Format>>();
        _lookups.GetAllAsync<Format>(Arg.Any<CancellationToken>()).Returns(lists.Task);
        var otherRead = new TaskCompletionSource<Book?>();
        _books.GetBookByIdAsync(1, Arg.Any<CancellationToken>()).Returns(otherRead.Task);
        var panel = DetailPanel();
        await panel.LoadBookAsync(BookId);

        var edit = panel.EnterEditModeCommand.ExecuteAsync(null);
        var other = panel.LoadBookAsync(1);
        lists.SetResult([]);
        await edit;

        Assert.False(panel.IsEditMode);
        otherRead.SetResult(new Book { BookId = 1, Title = "Other" });
        await other;
        Assert.Equal(1, panel.CurrentBook!.BookId);
    }

    [Fact]
    public async Task AnIsbnAnotherBookHas_IsNamed()
    {
        var viewModel = await OpenFullDetailsAsync();
        viewModel.EditIsbn = "9780306406157";
        _books.UpdateBookAsync(Arg.Any<Book>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new DuplicateIsbnException("9780306406157", new InvalidOperationException("unique")));

        await viewModel.SaveCommand.ExecuteAsync(null);

        Assert.True(viewModel.HasUnsavedChanges);
        await _windows.Received(1).ShowEditorMessageAsync(
            viewModel, string.Format(Resources.BookEdit_SaveFailed_DuplicateIsbn, "9780306406157"));
    }

    /// <summary>Another editor saved the book after this one read it: nothing is written, the edits stay, and the book is
    /// read, so a discard shows it as it is now.</summary>
    [Fact]
    public async Task ASaveFromABookChangedElsewhere_IsRefused_AndTheBookIsReadAgain()
    {
        var viewModel = await OpenFullDetailsAsync();
        viewModel.EditSubtitle = "Edited";
        _books.UpdateBookAsync(Arg.Any<Book>(), Arg.Any<CancellationToken>()).ThrowsAsync(new BookChangedElsewhereException(BookId));
        _books.GetBookByIdAsync(BookId, Arg.Any<CancellationToken>())
            .Returns(new Book { BookId = BookId, Title = "Original", Subtitle = "Changed elsewhere" });

        await viewModel.SaveCommand.ExecuteAsync(null);

        await _windows.Received(1).ShowEditorMessageAsync(viewModel, Resources.BookEdit_SaveRefused_ChangedElsewhere);
        await _books.DidNotReceive().UpdateBookContributorsAsync(
            Arg.Any<int>(), Arg.Any<IReadOnlyList<ContributorEntry>>(), Arg.Any<CancellationToken>());
        Assert.True(viewModel.HasUnsavedChanges);
        Assert.Equal("Edited", viewModel.EditSubtitle);
        Assert.Equal("Changed elsewhere", viewModel.CurrentBook!.Subtitle);

        Assert.True(await viewModel.ConfirmCloseAsync());

        Assert.Equal("Changed elsewhere", viewModel.EditSubtitle);
    }

    [Fact]
    public async Task ASaveRefusedForABookDeletedElsewhere_LetsGoOfIt()
    {
        var viewModel = await OpenFullDetailsAsync();
        var closed = false;
        viewModel.CloseWindow = () => closed = true;
        viewModel.EditSubtitle = "Edited";
        _books.UpdateBookAsync(Arg.Any<Book>(), Arg.Any<CancellationToken>()).ThrowsAsync(new BookChangedElsewhereException(BookId));
        _books.GetBookByIdAsync(BookId, Arg.Any<CancellationToken>()).Returns((Book?)null);

        await viewModel.SaveCommand.ExecuteAsync(null);

        Assert.True(closed);
        await _windows.DidNotReceive().ShowEditorMessageAsync(viewModel, Arg.Any<string>());
    }

    /// <summary>Full Details answered Discard when a library change asks every open editor: a later window's Keep editing
    /// leaves it open, so after a partial save not read again it reads the book, or, while it cannot, closes.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DiscardingFullDetailsOnItsQuestion_AfterAPartialSaveNotReadAgain_ReadsTheBookFirst(bool readable)
    {
        var canRead = false;
        Book? written = null;
        _books.UpdateBookAsync(Arg.Do<Book>(book => written = book), Arg.Any<CancellationToken>()).Returns(Task.CompletedTask);
        _books.GetBookByIdAsync(BookId, Arg.Any<CancellationToken>())
            .Returns(_ => written is null ? _stored : canRead ? written : throw new InvalidOperationException("connection lost"));
        _books.UpdateBookContributorsAsync(BookId, Arg.Any<IReadOnlyList<ContributorEntry>>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("disk full"));
        var viewModel = await OpenFullDetailsAsync();
        var closed = false;
        viewModel.CloseWindow = () => closed = true;
        viewModel.EditSubtitle = "Edited";
        await viewModel.SaveCommand.ExecuteAsync(null);
        canRead = readable;

        Assert.True(await viewModel.ConfirmCloseAsync());

        Assert.Equal(!readable, closed);
        if (readable)
            Assert.Equal("Edited", viewModel.EditSubtitle);
    }

    /// <summary>A whole save leaves nothing unsaved before its read-back, so another book can be selected meanwhile; the
    /// read of the book written does not take its place.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ABookSelectedWhileTheSavedOneIsReadBack_StaysSelected(bool readBackSucceeds)
    {
        Book? written = null;
        var readBack = new TaskCompletionSource<Book?>();
        _books.UpdateBookAsync(Arg.Do<Book>(book => written = book), Arg.Any<CancellationToken>()).Returns(Task.CompletedTask);
        _books.GetBookByIdAsync(BookId, Arg.Any<CancellationToken>()).Returns(_ => written is null ? Task.FromResult<Book?>(_stored) : readBack.Task);
        _books.GetBookByIdAsync(1, Arg.Any<CancellationToken>()).Returns(new Book { BookId = 1, Title = "Other" });
        var panel = DetailPanel();
        await panel.LoadBookAsync(BookId);
        await panel.EnterEditModeCommand.ExecuteAsync(null);
        panel.EditSubtitle = "Edited";

        var save = panel.SaveCommand.ExecuteAsync(null);
        await panel.LoadBookAsync(1);
        if (readBackSucceeds)
            readBack.SetResult(written);
        else
            readBack.SetException(new InvalidOperationException("connection lost"));
        await save;

        Assert.Equal(1, panel.CurrentBook!.BookId);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ABookSelectedBeforeTheSavedOneIsReadBack_StaysSelected(bool readBackSucceeds)
    {
        Book? written = null;
        var readBack = new TaskCompletionSource<Book?>();
        var other = new TaskCompletionSource<Book?>();
        _books.UpdateBookAsync(Arg.Do<Book>(book => written = book), Arg.Any<CancellationToken>()).Returns(Task.CompletedTask);
        _books.GetBookByIdAsync(BookId, Arg.Any<CancellationToken>()).Returns(_ => written is null ? Task.FromResult<Book?>(_stored) : readBack.Task);
        _books.GetBookByIdAsync(1, Arg.Any<CancellationToken>()).Returns(other.Task);
        var panel = DetailPanel();
        await panel.LoadBookAsync(BookId);
        await panel.EnterEditModeCommand.ExecuteAsync(null);
        panel.EditSubtitle = "Edited";

        var save = panel.SaveCommand.ExecuteAsync(null);
        var load = panel.LoadBookAsync(1);
        if (readBackSucceeds)
            readBack.SetResult(written);
        else
            readBack.SetException(new InvalidOperationException("connection lost"));
        await save;
        other.SetResult(new Book { BookId = 1, Title = "Other" });
        await load;

        Assert.Equal(1, panel.CurrentBook!.BookId);
    }

    /// <summary>A library that refuses a save from a copy whose time is not the stored one, as the book service does.</summary>
    private void CheckSavesAgainstTheStoredTime()
    {
        var storedTime = _stored.Updated;
        _books.UpdateBookAsync(Arg.Any<Book>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            var book = call.Arg<Book>();
            if (book.Updated != storedTime)
                throw new BookChangedElsewhereException(book.BookId);
            storedTime = storedTime.AddSeconds(1);
            book.Updated = storedTime;
            return Task.CompletedTask;
        });
    }

    /// <summary>The columns were written before the connection was lost: the retry starts from that write.</summary>
    [Fact]
    public async Task ARetryAfterTheColumnsWereWritten_IsNotRefusedByThatWrite()
    {
        CheckSavesAgainstTheStoredTime();
        var lost = true;
        _books.UpdateBookContributorsAsync(BookId, Arg.Any<IReadOnlyList<ContributorEntry>>(), Arg.Any<CancellationToken>())
            .Returns(_ => lost ? throw new InvalidOperationException("connection lost") : Task.CompletedTask);
        var viewModel = await OpenFullDetailsAsync(new RetryingWriteGuard(() => lost = false));
        viewModel.EditSubtitle = "Edited";

        await viewModel.SaveCommand.ExecuteAsync(null);

        await _books.Received(2).UpdateBookAsync(Arg.Any<Book>(), Arg.Any<CancellationToken>());
        await _windows.DidNotReceive().ShowEditorMessageAsync(Arg.Any<object>(), Arg.Any<string>());
        Assert.False(viewModel.HasUnsavedChanges);
    }

    /// <summary>The columns committed but the acknowledgement was lost: a retry finds the editor's own write and goes
    /// on, unless another editor saved in between.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ARetryAfterACommitWhoseAcknowledgementWasLost_IsRefusedOnlyForAnotherSave(bool anotherEditorSaved)
    {
        var storedTime = _stored.Updated;
        var attempts = 0;
        _books.UpdateBookAsync(Arg.Any<Book>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            var book = call.Arg<Book>();
            var readTime = book.Updated;
            book.Updated = _stored.Updated.AddSeconds(++attempts);
            if (readTime != storedTime)
                throw new BookChangedElsewhereException(book.BookId);
            storedTime = book.Updated;
            return attempts == 1 ? Task.FromException(new InvalidOperationException("connection lost")) : Task.CompletedTask;
        });
        _books.GetBookByIdAsync(BookId, Arg.Any<CancellationToken>()).Returns(_ =>
        {
            var stored = _stored.CopyOfColumns();
            stored.Updated = storedTime;
            return Task.FromResult<Book?>(stored);
        });
        var viewModel = await OpenFullDetailsAsync(new RetryingWriteGuard(() =>
        {
            if (anotherEditorSaved)
                storedTime = storedTime.AddMinutes(1);
        }));
        var told = new List<int>();
        var listener = new object();
        WeakReferenceMessenger.Default.Register<object, BookSavedMessage>(listener, (_, message) =>
        {
            if (message.Value == BookId) told.Add(message.Value);
        });
        viewModel.EditSubtitle = "Edited";

        await viewModel.SaveCommand.ExecuteAsync(null);

        WeakReferenceMessenger.Default.UnregisterAll(listener);
        await _books.Received(2).UpdateBookAsync(Arg.Any<Book>(), Arg.Any<CancellationToken>());
        if (anotherEditorSaved)
        {
            await _windows.Received(1).ShowEditorMessageAsync(viewModel, Resources.BookEdit_SaveRefused_ChangedElsewhere);
            await _books.DidNotReceive().UpdateBookContributorsAsync(BookId, Arg.Any<IReadOnlyList<ContributorEntry>>(), Arg.Any<CancellationToken>());
            Assert.True(viewModel.HasUnsavedChanges);
            Assert.Empty(told);
        }
        else
        {
            await _windows.DidNotReceive().ShowEditorMessageAsync(Arg.Any<object>(), Arg.Any<string>());
            await _books.Received(1).UpdateBookContributorsAsync(BookId, Arg.Any<IReadOnlyList<ContributorEntry>>(), Arg.Any<CancellationToken>());
            Assert.False(viewModel.HasUnsavedChanges);
            Assert.Equal([BookId], told);
        }
    }

    /// <summary>The columns committed but the acknowledgement was lost, and the save ends without a retry: the editor
    /// keeps the book it read and stays open, and the next save from it is refused rather than written over the library,
    /// keeping the edits.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ASaveEndedAfterACommitWhoseAcknowledgementWasLost_LeavesTheNextSaveRefused(bool discardedOnTheLoss)
    {
        var storedTime = _stored.Updated;
        var attempts = 0;
        Book? committed = null;
        _books.UpdateBookAsync(Arg.Any<Book>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            var book = call.Arg<Book>();
            var readTime = book.Updated;
            book.Updated = _stored.Updated.AddSeconds(++attempts);
            if (storedTime == book.Updated)
                return Task.CompletedTask;
            if (readTime != storedTime)
                throw new BookChangedElsewhereException(book.BookId);
            storedTime = book.Updated;
            committed = book.CopyOfColumns();
            return Task.FromException(new InvalidOperationException("connection lost"));
        });
        _books.GetBookByIdAsync(BookId, Arg.Any<CancellationToken>()).Returns(_ => committed ?? _stored);
        var viewModel = await OpenFullDetailsAsync(discardedOnTheLoss ? new DiscardingWriteGuard() : null);
        viewModel.EditSubtitle = "Edited";
        await viewModel.SaveCommand.ExecuteAsync(null);

        Assert.Equal("Stored", viewModel.CurrentBook!.Subtitle);
        Assert.Equal(discardedOnTheLoss ? "Stored" : "Edited", viewModel.EditSubtitle);
        viewModel.EditSubtitle = "Second";
        await viewModel.SaveCommand.ExecuteAsync(null);

        await _books.Received(2).UpdateBookAsync(Arg.Any<Book>(), Arg.Any<CancellationToken>());
        await _windows.Received(1).ShowEditorMessageAsync(viewModel, Resources.BookEdit_SaveRefused_ChangedElsewhere);
        Assert.Equal("Edited", committed!.Subtitle);
        Assert.Equal("Edited", viewModel.CurrentBook!.Subtitle);
        Assert.Equal("Second", viewModel.EditSubtitle);
        Assert.True(viewModel.HasUnsavedChanges);
    }

    /// <summary>Another editor saves between this editor's commit and its read: the editor does not take that save up
    /// beside a form that still holds its own, so its next save is refused rather than written over the other one.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ASaveByAnotherEditorBeforeTheReadBack_IsNotWrittenOver(bool creditsFail)
    {
        var storedTime = _stored.Updated;
        var stored = _stored;
        var writes = 0;
        _books.UpdateBookAsync(Arg.Any<Book>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            var book = call.Arg<Book>();
            var readTime = book.Updated;
            book.Updated = storedTime.AddSeconds(1);
            if (readTime != storedTime)
                throw new BookChangedElsewhereException(book.BookId);
            stored = book.CopyOfColumns();
            storedTime = book.Updated;
            if (++writes > 1)
                return Task.CompletedTask;
            var otherSave = book.CopyOfColumns();
            otherSave.AltTitle = "Another editor's";
            otherSave.Updated = book.Updated.AddSeconds(1);
            stored = otherSave;
            storedTime = otherSave.Updated;
            return Task.CompletedTask;
        });
        _books.GetBookByIdAsync(BookId, Arg.Any<CancellationToken>()).Returns(_ => stored);
        if (creditsFail)
            _books.UpdateBookContributorsAsync(BookId, Arg.Any<IReadOnlyList<ContributorEntry>>(), Arg.Any<CancellationToken>())
                .ThrowsAsync(new InvalidOperationException("disk full"));
        var viewModel = await OpenFullDetailsAsync();
        viewModel.EditSubtitle = "Edited";
        await viewModel.SaveCommand.ExecuteAsync(null);

        Assert.NotEqual("Another editor's", viewModel.CurrentBook!.AltTitle);
        Assert.Equal(creditsFail, viewModel.HasUnsavedChanges);
        viewModel.EditSubtitle = "Second";
        await viewModel.SaveCommand.ExecuteAsync(null);

        await _windows.Received(1).ShowEditorMessageAsync(viewModel, Resources.BookEdit_SaveRefused_ChangedElsewhere);
        Assert.Equal("Another editor's", stored.AltTitle);
        Assert.Equal("Another editor's", viewModel.CurrentBook!.AltTitle);
        Assert.Equal("Second", viewModel.EditSubtitle);
        Assert.True(viewModel.HasUnsavedChanges);
    }

    /// <summary>A save whose book could not be read afterwards: the next save starts from that write.</summary>
    [Fact]
    public async Task ASaveAfterOneNotReadBack_IsNotRefusedByIt()
    {
        CheckSavesAgainstTheStoredTime();
        var viewModel = await OpenFullDetailsAsync();
        _books.GetBookByIdAsync(BookId, Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("connection lost"));
        viewModel.EditSubtitle = "First";
        await viewModel.SaveCommand.ExecuteAsync(null);

        viewModel.EditSubtitle = "Second";
        await viewModel.SaveCommand.ExecuteAsync(null);

        await _books.Received(2).UpdateBookAsync(Arg.Any<Book>(), Arg.Any<CancellationToken>());
        await _windows.DidNotReceive().ShowEditorMessageAsync(viewModel, Resources.BookEdit_SaveRefused_ChangedElsewhere);
        Assert.False(viewModel.HasUnsavedChanges);
    }

    /// <summary>The user answers a lost connection with Retry, once the connection is back.</summary>
    private sealed class RetryingWriteGuard(Action reconnect) : IRemoteWriteGuard
    {
        public async Task<WriteResult> ExecuteAsync(Func<CancellationToken, Task> write, CancellationToken cancellationToken = default)
        {
            while (true)
            {
                try
                {
                    await write(cancellationToken);
                    return WriteResult.Saved;
                }
                catch (InvalidOperationException)
                {
                    reconnect();
                }
            }
        }
    }

    [Fact]
    public async Task TheFormIsDisabled_WhileTheBookIsWritten()
    {
        var viewModel = await OpenFullDetailsAsync();
        viewModel.EditSubtitle = "Edited";
        var writing = new TaskCompletionSource();
        _books.UpdateBookAsync(Arg.Any<Book>(), Arg.Any<CancellationToken>()).Returns(writing.Task);

        var save = viewModel.SaveCommand.ExecuteAsync(null);
        Assert.True(viewModel.IsSaving);
        writing.SetResult();
        await save;

        Assert.False(viewModel.IsSaving);
    }
}
