using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using BookDB.Data.Interfaces;
using BookDB.Desktop.Books;
using BookDB.Desktop.Cataloguing;
using BookDB.Desktop.Localization;
using BookDB.Desktop.Windows;
using BookDB.Logic.Books;
using BookDB.Logic.Library;
using BookDB.Models.Entities;
using BookDB.Models.Interfaces;
using CommunityToolkit.Mvvm.Messaging;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace BookDB.Desktop.Tests.Books;

/// <summary>
/// Leaving the detail panel with unsaved changes, for another book or to close the app: answering *Save* goes on only
/// when the book was saved. A save that fails or is refused keeps the edits, and says why.
/// </summary>
public sealed class DetailPanelUnsavedChangesTests
{
    private const int BookId = 7;

    private static async Task<(BookDetailViewModel ViewModel, IBookService Books, IWindowService Windows)> EditAsync()
    {
        var books = BookEditCategoryTests.BuildBookService();
        books.GetBookByIdAsync(BookId, Arg.Any<CancellationToken>()).Returns(new Book { BookId = BookId, Title = "Original" });
        var windows = Substitute.For<IWindowService>();
        windows.ShowUnsavedChangesDialogAsync(Arg.Any<string>()).Returns(UnsavedChangesResult.Save);

        var viewModel = new BookDetailViewModel(
            new WeakReferenceMessenger(), books, Substitute.For<IBookImageService>(), BookEditCategoryTests.BuildLookupService(),
            windows, Substitute.For<IFilePickerService>(), new Helpers.PassThroughWriteGuard(), Substitute.For<IHttpClientFactory>(),
            Substitute.For<ILoanService>(), Substitute.For<IConnectionHealthMonitor>(), Substitute.For<IConnectionFailureClassifier>(),
            Substitute.For<IRecatalogFlowService>(), Substitute.For<IDefaultCurrencyService>());
        await viewModel.LoadBookAsync(BookId);
        await viewModel.EnterEditModeCommand.ExecuteAsync(null);
        viewModel.EditSubtitle = "Edited";
        Assert.True(viewModel.HasUnsavedChanges);
        return (viewModel, books, windows);
    }

    private static async Task AssertStaysAsync(BookDetailViewModel viewModel, IWindowService windows, string message)
    {
        Assert.False(await viewModel.TryNavigateAwayAsync());

        Assert.True(viewModel.HasUnsavedChanges);
        Assert.True(viewModel.IsEditMode);
        Assert.Equal("Edited", viewModel.EditSubtitle);
        await windows.Received(1).ShowEditorMessageAsync(viewModel, message);
    }

    [Fact]
    public async Task AnsweringSave_WhenTheSaveFails_Stays()
    {
        var (viewModel, books, windows) = await EditAsync();
        books.UpdateBookAsync(Arg.Any<Book>(), Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("disk full"));

        await AssertStaysAsync(viewModel, windows, Resources.BookEdit_SaveFailed_Message);
    }

    [Fact]
    public async Task AnsweringSave_WithoutATitle_StaysAndSaysWhy()
    {
        var (viewModel, books, windows) = await EditAsync();
        viewModel.EditTitle = " ";

        await AssertStaysAsync(viewModel, windows, Resources.BookEdit_SaveRefused_NoTitle);
        await books.DidNotReceive().UpdateBookAsync(Arg.Any<Book>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AnsweringSave_WithACurrencyThatIsNoCode_StaysAndNamesTheField()
    {
        var (viewModel, books, windows) = await EditAsync();
        viewModel.EditPurchaseCurrency.Text = "XYZW";

        await AssertStaysAsync(viewModel, windows,
            string.Format(Resources.BookEdit_SaveRefused_Values, viewModel.EditPurchaseCurrency.AccessibleName));
        await books.DidNotReceive().UpdateBookAsync(Arg.Any<Book>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AnsweringSave_WhenTheSaveSucceeds_GoesOn()
    {
        var (viewModel, _, windows) = await EditAsync();

        Assert.True(await viewModel.TryNavigateAwayAsync());

        Assert.False(viewModel.HasUnsavedChanges);
        await windows.DidNotReceive().ShowEditorMessageAsync(Arg.Any<object>(), Arg.Any<string>());
    }
}
