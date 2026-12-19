using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using BookDB.Desktop.Books;
using BookDB.Desktop.Cataloguing;
using BookDB.Desktop.Tests.Helpers;
using BookDB.Logic.Books;
using BookDB.Logic.Library;
using BookDB.Models.Entities;
using CommunityToolkit.Mvvm.Messaging;
using NSubstitute;
using Xunit;

namespace BookDB.Desktop.Tests.Books;

/// <summary>
/// The list's re-catalog entry points hand every book — ISBN-less ones included — to the shared
/// flow, so no path silently drops a book the flow could have prompted for.
/// </summary>
public class BookListRecatalogTests
{
    private static (BookListViewModel Vm, TestLookupServiceFactory Factory, IRecatalogFlowService Flow) CreateSut()
    {
        var factory = new TestLookupServiceFactory();
        var flow = Substitute.For<IRecatalogFlowService>();
        var vm = new BookListViewModel(
            new WeakReferenceMessenger(),
            factory.BookService,
            factory.BookSearchService,
            new BookListThumbnailLoader(factory.BookImageService),
            new TestLookupServiceFactory.NullWindowService(),
            new TestLookupServiceFactory.NullSettingsService(),
            factory.LookupService,
            new TestLookupServiceFactory.NullClipboardService(),
            Substitute.For<ILoanService>(),
            Substitute.For<IConnectionHealthMonitor>(),
            Substitute.For<BookDB.Data.Interfaces.IConnectionFailureClassifier>(),
            flow);
        return (vm, factory, flow);
    }

    [Fact]
    public async Task RecatalogSelected_PassesEverySelectedBook_IsbnLessIncluded()
    {
        var (vm, factory, flow) = CreateSut();
        using (factory)
        {
            vm.SelectedBooks.Add(new BookRowViewModel { BookId = 1, Title = "Has Isbn", Isbn = "9780441013593" });
            vm.SelectedBooks.Add(new BookRowViewModel { BookId = 2, Title = "No Isbn" });

            await vm.RecatalogSelectedCommand.ExecuteAsync(null);

            await flow.Received(1).RecatalogAsync(Arg.Is<IReadOnlyList<RecatalogCandidate>>(books =>
                books != null &&
                books.Count == 2 &&
                books[0] == new RecatalogCandidate(1, "Has Isbn", "9780441013593") &&
                books[1] == new RecatalogCandidate(2, "No Isbn", null)));
        }
    }

    [Fact]
    public async Task RecatalogAll_QueuesEveryBookInTheView_BeyondTheLoadedPage()
    {
        var (vm, factory, flow) = CreateSut();
        using (factory)
        {
            await using (var db = factory.DbContextFactory.CreateDbContext())
            {
                for (var i = 1; i <= 250; i++)
                    db.Books.Add(new Book { Title = $"Book {i:D4}", Isbn = i % 2 == 0 ? null : $"isbn-{i}" });
                await db.SaveChangesAsync(TestContext.Current.CancellationToken);
            }
            await vm.LoadBooksAsync(TestContext.Current.CancellationToken);
            Assert.True(vm.Books.Count < vm.FilteredTotal);

            await vm.RecatalogAllAsync();

            await flow.Received(1).RecatalogAsync(Arg.Is<IReadOnlyList<RecatalogCandidate>>(books =>
                books != null &&
                books.Count == vm.FilteredTotal &&
                books.Count == 250 &&
                books.Any(b => b.Title == "Book 0250" && b.Isbn == null) &&
                books.Any(b => b.Title == "Book 0249" && b.Isbn == "isbn-249")));
        }
    }

    [Fact]
    public async Task RecatalogAll_WithNoBooks_StartsNothing()
    {
        var (vm, factory, flow) = CreateSut();
        using (factory)
        {
            await vm.RecatalogAllAsync();

            await flow.DidNotReceiveWithAnyArgs().RecatalogAsync(default!);
        }
    }
}
