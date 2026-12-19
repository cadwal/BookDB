using System.Linq;
using System.Threading.Tasks;
using BookDB.Logic.Import;
using BookDB.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace BookDB.TestSupport;

// Which library book a backup book is: each library book answers for one title and day, and one ISBN is one book.
public abstract partial class ReaderwareImportCases
{
    private static ParsedBook Entered(int rowKey, string title, string? isbn = null, string? keywords = null) =>
        new() { RowKey = rowKey, Title = title, Isbn = isbn, DateEntered = EnteredDay, Keywords = keywords };

    private async Task<(ImportPreview Preview, ImportResult Result)> PreviewAndImportAsync(ParsedBackup backup, string policy = "FillMissing")
    {
        var parser = new OneBackup(backup);
        var preview = await new ImportService(Factory, parser, new Policy(policy), NullLogger<ImportService>.Instance)
            .PreviewAsync("backup", await CollectionIdAsync(), Token);
        return (preview, await ImportAsync(parser, policy: policy));
    }

    [Fact]
    public async Task TwoBooksWithOneTitleAndDay_EachFindTheirOwn_OnASecondImport()
    {
        SkipUnlessAvailable();
        ParsedBackup Twins(string? first, string? second) => new()
        {
            Books = [Entered(1, "Twins", keywords: first), Entered(2, "Twins", keywords: second)],
            Borrowers = [Borrower(1, "Otto")],
            Loans = [Loan(1, 1, 1), Loan(2, 2, 1)],
        };
        await ImportAsync(new OneBackup(Twins(null, null)));

        var (_, second) = await PreviewAndImportAsync(Twins("the first's", "the second's"));

        Assert.Equal((0, 2, 0), (second.Imported, second.Updated, second.LoansAdded));
        await using var db = await Factory.CreateDbContextAsync(Token);
        Assert.Equal(["the first's", "the second's"], await db.Books.OrderBy(book => book.BookId).Select(book => book.Keywords).ToListAsync(Token));
    }

    [Fact]
    public async Task ABookFoundByItsIsbn_IsNotAlsoTakenByAnotherWithItsTitleAndDay()
    {
        SkipUnlessAvailable();
        var withIsbnId = await AddLibraryBookAsync(new Book { Title = "Twins", Isbn = "9780000000701" });
        var withoutIsbnId = await AddLibraryBookAsync(new Book { Title = "Twins" });

        await ImportAsync(new OneBackup(new ParsedBackup
        {
            Books = [Entered(1, "Twins", keywords: "without"), Entered(2, "Twins", "9780000000701", "with")],
        }));

        Assert.Equal(("with", "without"), ((await LibraryBookAsync(withIsbnId)).Keywords, (await LibraryBookAsync(withoutIsbnId)).Keywords));
    }

    [Fact]
    public async Task ABookThatRepeatsAnIsbn_IsNamed_InThePreviewAndTheReport_NewAndAlreadyInTheLibrary()
    {
        SkipUnlessAvailable();
        var backup = new ParsedBackup
        {
            Books =
            [
                Entered(1, "First copy", "9780000000702"), Entered(2, "Second copy", "9780000000702", "the second's"),
                Entered(3, "Another book", "9780000000703"),
            ],
        };
        var repeated = new ImportMessage(ImportMessageKind.IsbnRepeated, Book: "Second copy", Value: "9780000000702");

        foreach (var expectedNew in new[] { 2, 0 })
        {
            var (preview, result) = await PreviewAndImportAsync(backup);

            Assert.Equal((expectedNew, expectedNew), (preview.NewBooks!.Count, result.Imported));
            Assert.Equal(repeated, Assert.Single(preview.Warnings));
            Assert.Equal(repeated, Assert.Single(result.Messages));
        }
    }

    [Fact]
    public async Task ABookThatRepeatsTheIsbnOfOneThatFailed_ComesAcrossItself_AndIsNotNamed()
    {
        SkipUnlessAvailable();
        var first = Entered(1, "Fails", "9780000000704");
        first.ResolvedCategoryNames = ["A category"];

        var result = await ImportAsync(
            new OneBackup(new ParsedBackup { Books = [first, Entered(2, "Comes across", "9780000000704")] }), new Refuses<BookCategory>(Factory));

        Assert.Equal(new ImportMessage(ImportMessageKind.BookFailed, Book: "Fails"), Assert.Single(result.Messages));
        await using var db = await Factory.CreateDbContextAsync(Token);
        Assert.Equal("Comes across", (await db.Books.SingleAsync(Token)).Title);
    }

    [Theory]
    [InlineData("FillMissing", true)]
    [InlineData("FillMissing", false)]
    [InlineData("Overwrite", true)]
    [InlineData("Overwrite", false)]
    public async Task AnIsbnOnTwoBooks_OneOfThemInTheLibraryWithoutIt_IsThatBook_WhicheverComesFirst(string policy, bool matchedFirst)
    {
        SkipUnlessAvailable();
        var bookId = await AddLibraryBookAsync(new Book { Title = "Here without its ISBN" });
        var here = Entered(1, "Here without its ISBN", "9780000000705");
        var other = Entered(2, "Not here", "9780000000705");

        var (preview, result) = await PreviewAndImportAsync(
            new ParsedBackup { Books = matchedFirst ? [here, other] : [other, here] }, policy);

        Assert.Equal(ImportMessageKind.IsbnRepeated, Assert.Single(result.Messages).Kind);
        Assert.Empty(preview.NewBooks!);
        Assert.Equal(2, preview.MatchedBookCount);
        await using var db = await Factory.CreateDbContextAsync(Token);
        var book = await db.Books.SingleAsync(Token);
        Assert.Equal((bookId, "9780000000705"), (book.BookId, book.Isbn));
    }

    [Fact]
    public async Task TwoBackupBooksThatAreOneLibraryBook_AreListedAsTheImportFillsThem()
    {
        SkipUnlessAvailable();
        await AddLibraryBookAsync(new Book { Title = "One book", Isbn = "9780000000706" });
        var first = FillableBook(1, "One book", "9780000000706");
        var second = FillableBook(2, "One book again", "9780000000706");
        first.Keywords = null;

        var (preview, result) = await PreviewAndImportAsync(new ParsedBackup { Books = [first, second] });

        Assert.Equal(Listed(preview.Fills), Listed(result.Fills));
        Assert.Equal([ImportFillField.Keywords], result.Fills!.Where(fill => fill.Book == "One book again").Select(fill => fill.Field));
    }
}
