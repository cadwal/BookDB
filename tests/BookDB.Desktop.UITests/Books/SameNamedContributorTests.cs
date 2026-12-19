using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Threading;
using BookDB.Data.DbContexts;
using BookDB.Desktop.Books;
using BookDB.Desktop.UITests.Harness;
using BookDB.Logic.Books;
using BookDB.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BookDB.Desktop.UITests.Books;

/// <summary>Two people may have one name: saving a book keeps its credit with the one who has it.</summary>
public class SameNamedContributorTests : HeadlessTest
{
    private const string Name = "Jan Berglin";

    [Fact]
    public async Task SavingAnotherField_LeavesTheCreditWithItsPerson()
    {
        var ct = TestContext.Current.CancellationToken;
        await RunUi(async () =>
        {
            using var host = TestHost.Create();
            var (bookId, people) = await SeedAsync(host, creditBoth: false, ct);
            var vm = await OpenAsync(host, bookId);

            vm.EditSubtitle = "Second printing";
            await vm.SaveCommand.ExecuteAsync(null);

            Assert.Equal([people[1]], await CreditedAsync(host, bookId, ct));
        });
    }

    [Fact]
    public async Task RemovingOneOfTwo_LeavesTheOther()
    {
        var ct = TestContext.Current.CancellationToken;
        await RunUi(async () =>
        {
            using var host = TestHost.Create();
            var (bookId, people) = await SeedAsync(host, creditBoth: true, ct);
            var vm = await OpenAsync(host, bookId);

            vm.RemoveContributorCommand.Execute(vm.Contributors[0]);
            await vm.SaveCommand.ExecuteAsync(null);

            Assert.Equal([people[1]], await CreditedAsync(host, bookId, ct));
        });
    }

    [Fact]
    public async Task RetypingTheName_CreditsThePersonItNames()
    {
        var ct = TestContext.Current.CancellationToken;
        await RunUi(async () =>
        {
            using var host = TestHost.Create();
            var (bookId, people) = await SeedAsync(host, creditBoth: false, ct);
            var vm = await OpenAsync(host, bookId);

            vm.Contributors[0].SearchText = "Somebody Else";
            await vm.SaveCommand.ExecuteAsync(null);

            var credited = Assert.Single(await CreditedAsync(host, bookId, ct));
            Assert.DoesNotContain(credited, people);
        });
    }

    private static async Task<(int BookId, int[] People)> SeedAsync(TestHost host, bool creditBoth, CancellationToken ct)
    {
        await using var db = await host.Resolve<IDbContextFactory<BookDbContext>>().CreateDbContextAsync(ct);
        var people = new[] { new Person { DisplayName = Name, SortName = "Berglin, Jan" }, new Person { DisplayName = Name, SortName = "Berglin, Jan" } };
        foreach (var person in people)
        {
            db.People.Add(person);
            await db.SaveChangesAsync(ct);
        }
        var roleId = await db.ContributorRoles.Where(role => role.Code == "Author").Select(role => role.ContributorRoleId).SingleAsync(ct);
        var book = new Book { Title = "Credited" };
        foreach (var person in creditBoth ? people : people[1..])
            book.Contributors.Add(new BookContributor { PersonId = person.PersonId, ContributorRoleId = roleId, SortOrder = book.Contributors.Count });
        db.Books.Add(book);
        await db.SaveChangesAsync(ct);
        return (book.BookId, [.. people.Select(person => person.PersonId)]);
    }

    private static async Task<FullDetailsWindowViewModel> OpenAsync(TestHost host, int bookId)
    {
        var vm = host.Resolve<FullDetailsWindowViewModel>();
        Assert.True(await vm.LoadBookAsync(bookId));
        Dispatcher.UIThread.RunJobs(DispatcherPriority.ApplicationIdle);
        return vm;
    }

    private static async Task<int[]> CreditedAsync(TestHost host, int bookId, CancellationToken ct) =>
        [.. (await host.Resolve<IBookService>().GetBookByIdAsync(bookId, ct))!.Contributors.Select(credit => credit.PersonId)];
}
