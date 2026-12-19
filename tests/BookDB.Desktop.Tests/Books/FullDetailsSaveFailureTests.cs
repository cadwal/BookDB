using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using BookDB.Desktop.Books;
using BookDB.Desktop.Library;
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
/// A save that fails in Full Details leaves the edits in the form, says so, and keeps the window open;
/// a write the user chose to discard after a lost connection still lets it close.
/// </summary>
public sealed class FullDetailsSaveFailureTests
{
    private const int BookId = 7;

    private sealed class DiscardingWriteGuard : IRemoteWriteGuard
    {
        public Task<WriteResult> ExecuteAsync(Func<CancellationToken, Task> write, CancellationToken cancellationToken = default) =>
            Task.FromResult(WriteResult.Discarded);
    }

    private static async Task<(FullDetailsWindowViewModel ViewModel, IBookService Books, IWindowService Windows)> OpenEditedAsync(
        IRemoteWriteGuard? writeGuard = null)
    {
        var books = BookEditCategoryTests.BuildBookService();
        books.GetBookByIdAsync(BookId, Arg.Any<CancellationToken>()).Returns(new Book { BookId = BookId, Title = "Original" });
        var windows = Substitute.For<IWindowService>();
        windows.ShowUnsavedChangesDialogAsync(Arg.Any<string>()).Returns(UnsavedChangesResult.Save);

        var viewModel = new FullDetailsWindowViewModel(
            books, Substitute.For<IBookImageService>(), BookEditCategoryTests.BuildLookupService(),
            Substitute.For<IFilePickerService>(), Substitute.For<IMessenger>(), windows,
            writeGuard ?? new Helpers.PassThroughWriteGuard(), Substitute.For<IHttpClientFactory>(),
            Substitute.For<ILoanService>(), Substitute.For<IConnectionHealthMonitor>(),
            Substitute.For<BookDB.Data.Interfaces.IConnectionFailureClassifier>(), Substitute.For<BookDB.Logic.Books.IDefaultCurrencyService>());
        Assert.True(await viewModel.LoadBookAsync(BookId));
        viewModel.EditTitle = "Edited";
        Assert.True(viewModel.HasUnsavedChanges);
        return (viewModel, books, windows);
    }

    [Fact]
    public async Task ASaveThatFails_KeepsTheEditsAndSaysSo()
    {
        var (viewModel, books, windows) = await OpenEditedAsync();
        books.UpdateBookAsync(Arg.Any<Book>(), Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("disk full"));

        await viewModel.SaveCommand.ExecuteAsync(null);

        Assert.True(viewModel.HasUnsavedChanges);
        Assert.Equal("Edited", viewModel.EditTitle);
        await windows.Received(1).ShowEditorMessageAsync(viewModel, Resources.BookEdit_SaveFailed_Message);
    }

    [Fact]
    public async Task ClosingWithSave_WhenTheSaveFails_StaysOpen()
    {
        var (viewModel, books, windows) = await OpenEditedAsync();
        books.UpdateBookAsync(Arg.Any<Book>(), Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("disk full"));

        var mayClose = await viewModel.ConfirmCloseAsync();

        Assert.False(mayClose);
        Assert.True(viewModel.HasUnsavedChanges);
        Assert.Equal("Edited", viewModel.EditTitle);
        await windows.Received(1).ShowEditorMessageAsync(viewModel, Resources.BookEdit_SaveFailed_Message);
    }

    [Fact]
    public async Task ClosingWithSave_WhenTheSaveSucceeds_Closes()
    {
        var (viewModel, _, windows) = await OpenEditedAsync();

        var mayClose = await viewModel.ConfirmCloseAsync();

        Assert.True(mayClose);
        Assert.False(viewModel.HasUnsavedChanges);
        await windows.DidNotReceive().ShowEditorMessageAsync(Arg.Any<object>(), Arg.Any<string>());
    }

    [Fact]
    public async Task ClosingWithSave_WhenTheWriteIsDiscarded_Closes()
    {
        var (viewModel, books, windows) = await OpenEditedAsync(new DiscardingWriteGuard());

        var mayClose = await viewModel.ConfirmCloseAsync();

        Assert.True(mayClose);
        Assert.False(viewModel.HasUnsavedChanges);
        await books.DidNotReceive().UpdateBookAsync(Arg.Any<Book>(), Arg.Any<CancellationToken>());
        await windows.DidNotReceive().ShowEditorMessageAsync(Arg.Any<object>(), Arg.Any<string>());
    }
}
