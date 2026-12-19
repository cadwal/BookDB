using BookDB.Desktop.Books;
using BookDB.Desktop.Tests.Helpers;
using BookDB.Logic.Books;
using CommunityToolkit.Mvvm.Messaging;
using NSubstitute;
using Xunit;

namespace BookDB.Desktop.Tests.Books;

/// <summary>
/// Tests for BookListViewModel CanCheckOut/CanCheckIn enable/disable logic.
/// </summary>
public sealed class LoanContextMenuTests
{
    private static (BookListViewModel vm, TestLookupServiceFactory factory) CreateSut()
    {
        var factory = new TestLookupServiceFactory();
        var messenger = new WeakReferenceMessenger();
        var loanService = Substitute.For<ILoanService>();
        var vm = new BookListViewModel(
            messenger,
            factory.BookService,
            factory.BookSearchService,
            new BookListThumbnailLoader(factory.BookImageService),
            new TestLookupServiceFactory.NullWindowService(),
            new TestLookupServiceFactory.NullSettingsService(),
            factory.LookupService,
            new TestLookupServiceFactory.NullClipboardService(),
            loanService,
            Substitute.For<BookDB.Logic.Library.IConnectionHealthMonitor>(),
            Substitute.For<BookDB.Data.Interfaces.IConnectionFailureClassifier>(),
            Substitute.For<BookDB.Desktop.Cataloguing.IRecatalogFlowService>());
        return (vm, factory);
    }

    [Fact]
    public void CanCheckOut_TrueWhenNotLoaned()
    {
        var (vm, factory) = CreateSut();
        using (factory)
        {
            vm.SelectedBooks.Add(new BookRowViewModel { BookId = 1, Title = "Test Book", IsLoaned = false });
            Assert.True(vm.CheckOutCommand.CanExecute(null));
        }
    }

    [Fact]
    public void CanCheckOut_FalseWhenLoaned()
    {
        var (vm, factory) = CreateSut();
        using (factory)
        {
            vm.SelectedBooks.Add(new BookRowViewModel { BookId = 1, Title = "Test Book", IsLoaned = true });
            Assert.False(vm.CheckOutCommand.CanExecute(null));
        }
    }

    [Fact]
    public void CanCheckIn_TrueWhenLoaned()
    {
        var (vm, factory) = CreateSut();
        using (factory)
        {
            vm.SelectedBooks.Add(new BookRowViewModel { BookId = 1, Title = "Test Book", IsLoaned = true });
            Assert.True(vm.CheckInCommand.CanExecute(null));
        }
    }

    [Fact]
    public void CanCheckIn_FalseWhenNotLoaned()
    {
        var (vm, factory) = CreateSut();
        using (factory)
        {
            vm.SelectedBooks.Add(new BookRowViewModel { BookId = 1, Title = "Test Book", IsLoaned = false });
            Assert.False(vm.CheckInCommand.CanExecute(null));
        }
    }
}
