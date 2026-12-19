using System.Linq;
using System.Threading.Tasks;
using BookDB.Logic.Import;
using BookDB.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace BookDB.TestSupport;

// The names a book brings into the library's lists: found as the engine compares them, and added only when used.
public abstract partial class ReaderwareImportCases
{
    // MySQL's and MariaDB's collation holds a name with and without its accents, or its trailing space, as one;
    // SQLite and PostgreSQL hold them apart. No engine refuses the book, and where the library's name is used the
    // preview and the report say so.
    [Fact]
    public async Task NamesTheEngineHoldsAsOne_GiveEveryBookItsPublisher_InTheLibraryAndInTheBackup()
    {
        SkipUnlessAvailable();
        await using (var db = await Factory.CreateDbContextAsync(Token))
        {
            db.Publishers.Add(new Publisher { Name = "\u00c9ditions" });
            await db.SaveChangesAsync(Token);
        }
        string[] names = ["\u00c9ditions", "Editions", "Editions ", "F\u00f6rlaget", "Forlaget"];
        var backup = new OneBackup(new ParsedBackup
        {
            Books = names.Select((name, index) => new ParsedBook
            {
                RowKey = index + 1, Title = $"Book {index}", Isbn = $"978000000080{index}", PublisherName = name,
            }).ToList(),
        });
        var filedInTheLibrary = new ImportMessage(ImportMessageKind.FiledUnderLibraryName, Value: "Editions", LibraryValue: "\u00c9ditions");
        var filedInTheBackup = new ImportMessage(ImportMessageKind.FiledUnderLibraryName, Value: "Forlaget", LibraryValue: "F\u00f6rlaget");

        var preview = await new ImportService(Factory, backup, new Policy("FillMissing"), NullLogger<ImportService>.Instance)
            .PreviewAsync("backup", await CollectionIdAsync(), Token);
        var result = await ImportAsync(backup);

        if (TakesAccentsAsOne)
        {
            Assert.Contains(filedInTheLibrary, preview.Warnings);
            Assert.Contains(filedInTheLibrary, result.Messages);
            Assert.Contains(filedInTheBackup, result.Messages);
            Assert.All(result.Messages, message => Assert.Equal(ImportMessageKind.FiledUnderLibraryName, message.Kind));
        }
        else
        {
            Assert.DoesNotContain(preview.Warnings, message => message.Kind == ImportMessageKind.FiledUnderLibraryName);
            Assert.Empty(result.Messages);
        }
        await using var check = await Factory.CreateDbContextAsync(Token);
        Assert.Equal(names.Length, await check.Books.CountAsync(book => book.PublisherId != null, Token));
    }

    [Fact]
    public async Task FillingIn_AddsNoNameToAList_ForAFieldTheBookKeeps()
    {
        SkipUnlessAvailable();
        int bookId;
        await using (var db = await Factory.CreateDbContextAsync(Token))
        {
            var publisher = new Publisher { Name = "Kept publisher" };
            db.Publishers.Add(publisher);
            await db.SaveChangesAsync(Token);
            bookId = await AddLibraryBookAsync(new Book { Title = "Mine", Isbn = "9780000000810", PublisherId = publisher.PublisherId });
        }

        await ImportAsync(new OneBackup(new ParsedBackup
        {
            Books =
            [
                new ParsedBook
                {
                    RowKey = 1, Title = "Mine", Isbn = "9780000000810", PublisherName = "The backup's publisher", SeriesName = "The backup's series",
                },
            ],
        }));

        Assert.Equal("Kept publisher", (await LibraryBookAsync(bookId)).Publisher?.Name);
        await using var check = await Factory.CreateDbContextAsync(Token);
        Assert.Equal(0, await check.Publishers.CountAsync(publisher => publisher.Name == "The backup's publisher", Token));
        Assert.Equal(1, await check.Series.CountAsync(series => series.Name == "The backup's series", Token));
    }
}
