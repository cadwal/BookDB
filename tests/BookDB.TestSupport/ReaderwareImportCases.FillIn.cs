using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using BookDB.Logic.Import;
using BookDB.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BookDB.TestSupport;

// Filling in what is missing, adding new books only and overwriting: what each does to a book already in the library.
public abstract partial class ReaderwareImportCases
{
    private static readonly DateTime EnteredDay = Utc(2020, 5, 17);

    private static readonly byte[] SomeImage = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3, 4];

    private async Task<int> AddLibraryBookAsync(Book book)
    {
        await using var db = await Factory.CreateDbContextAsync(Token);
        book.CollectionId ??= await db.Collections.Select(collection => collection.CollectionId).FirstAsync(Token);
        if (book.Added == default) book.Added = EnteredDay;
        if (book.Updated == default) book.Updated = EnteredDay;
        db.Books.Add(book);
        await db.SaveChangesAsync(Token);
        return book.BookId;
    }

    private async Task<Book> LibraryBookAsync(int bookId)
    {
        await using var db = await Factory.CreateDbContextAsync(Token);
        return await db.Books
            .Include(book => book.Publisher)
            .Include(book => book.Contributors).ThenInclude(link => link.Person)
            .Include(book => book.Categories).ThenInclude(link => link.Category)
            .Include(book => book.Images)
            .AsSplitQuery()
            .SingleAsync(book => book.BookId == bookId, Token);
    }

    private static ParsedBook FillableBook(int rowKey, string title, string isbn) => new()
    {
        RowKey = rowKey,
        Title = title,
        Isbn = isbn,
        DateEntered = EnteredDay,
        Subtitle = "The backup's subtitle",
        Keywords = "the backup's keywords",
        PublisherName = "The Backup's Publisher",
        ResolvedContributors = [("Author", "Anna Säkerhetskopia", "Säkerhetskopia, Anna"), ("Author", "Bo Säkerhetskopia", "Säkerhetskopia, Bo")],
        ResolvedCategoryNames = ["Backup category"],
    };

    // A fill's value as text the same in the preview and the report, lists and records included.
    private static string Flat(ImportFill fill) => fill.Value switch
    {
        IEnumerable<string> names => string.Join("; ", names),
        IEnumerable<ImportFillLoan> loans => string.Join("; ", loans),
        IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
        _ => fill.Value.ToString() ?? string.Empty,
    };

    private static (string Book, ImportFillField Field, string Value)[] Listed(IEnumerable<ImportFill>? fills) =>
        (fills ?? []).Select(fill => (fill.Book, fill.Field, Flat(fill))).ToArray();

    [Fact]
    public async Task FillingIn_FillsAnEmptyField_KeepsAFilledOne_AndStampsTheImportsTime()
    {
        SkipUnlessAvailable();
        var bookId = await AddLibraryBookAsync(new Book { Title = "Mine", Isbn = "9780000000101", Subtitle = "My subtitle" });
        var before = DateTime.UtcNow;

        var result = await ImportAsync(new OneBackup(new ParsedBackup { Books = [FillableBook(1, "Theirs", "9780000000101")] }));

        var book = await LibraryBookAsync(bookId);
        Assert.Equal(("Mine", "My subtitle", "the backup's keywords", "The Backup's Publisher"),
            (book.Title, book.Subtitle, book.Keywords, book.Publisher?.Name));
        Assert.True(book.Updated >= before.AddSeconds(-1));
        Assert.Equal(1, result.Updated);
        var fields = Listed(result.Fills).Select(fill => fill.Field).ToArray();
        Assert.Contains(ImportFillField.Keywords, fields);
        Assert.Contains(ImportFillField.Publisher, fields);
        Assert.DoesNotContain(ImportFillField.Subtitle, fields);
    }

    [Fact]
    public async Task ABookLeftUnsigned_IsSigned_ByFillingInAndByOverwriting_AndNoBookIsUnsigned()
    {
        SkipUnlessAvailable();
        foreach (var (policy, isbn) in new[] { ("FillMissing", "978000000011"), ("Overwrite", "978000000012") })
        {
            var unsignedId = await AddLibraryBookAsync(new Book { Title = "Left unsigned", Isbn = isbn + "1" });
            var signedId = await AddLibraryBookAsync(new Book { Title = "Signed by hand", Isbn = isbn + "2", Signed = true });
            var backup = new OneBackup(new ParsedBackup
            {
                Books =
                [
                    new ParsedBook { RowKey = 1, Title = "Left unsigned", Isbn = isbn + "1", Signed = true },
                    new ParsedBook { RowKey = 2, Title = "Signed by hand", Isbn = isbn + "2" },
                ],
            });
            var service = new ImportService(Factory, backup, new Policy(policy),
                Microsoft.Extensions.Logging.Abstractions.NullLogger<ImportService>.Instance);

            var preview = await service.PreviewAsync("backup", await CollectionIdAsync(), Token);
            var result = await ImportAsync(backup, policy: policy);

            Assert.Equal([("Left unsigned", ImportFillField.Signed, "True")], Listed(preview.Fills));
            Assert.Equal(1, result.Updated);
            Assert.True((await LibraryBookAsync(unsignedId)).Signed);
            Assert.True((await LibraryBookAsync(signedId)).Signed);
        }
    }

    [Fact]
    public async Task Overwriting_TakesTheReadingLevel_AndTheCollectionOfABookInNone_AndStampsOnlyWhatChanged()
    {
        SkipUnlessAvailable();
        var bookId = await AddLibraryBookAsync(new Book { Title = "Levelled", Isbn = "9780000000131" });
        await using (var db = await Factory.CreateDbContextAsync(Token))
            await db.Books.Where(book => book.BookId == bookId)
                .ExecuteUpdateAsync(set => set.SetProperty(book => book.CollectionId, (int?)null), Token);
        var backup = new OneBackup(new ParsedBackup
        {
            Books = [new ParsedBook { RowKey = 1, Title = "Levelled", Isbn = "9780000000131", ReadingLevelName = "The backup's level" }],
        });

        var first = await ImportAsync(backup, policy: "Overwrite");
        var overwritten = await LibraryBookAsync(bookId);
        var second = await ImportAsync(backup, policy: "Overwrite");

        Assert.NotNull(overwritten.ReadingLevelId);
        Assert.Equal(await CollectionIdAsync(), overwritten.CollectionId);
        Assert.Equal((1, 0), (first.Updated, second.Updated));
        Assert.Equal(overwritten.Updated, (await LibraryBookAsync(bookId)).Updated);
    }

    [Fact]
    public async Task FillingIn_GivesPeopleAndCategories_OnlyToABookThatHasNone()
    {
        SkipUnlessAvailable();
        int withOneId;
        await using (var db = await Factory.CreateDbContextAsync(Token))
        {
            var collectionId = await db.Collections.Select(collection => collection.CollectionId).FirstAsync(Token);
            var person = new Person { DisplayName = "Kept Author", SortName = "Author, Kept" };
            var category = new Category { Name = "Kept category" };
            var withOne = new Book { Title = "Has one", Isbn = "9780000000201", CollectionId = collectionId, Added = EnteredDay, Updated = EnteredDay };
            db.Books.Add(withOne);
            db.People.Add(person);
            db.Categories.Add(category);
            await db.SaveChangesAsync(Token);
            var authorRole = await db.ContributorRoles.Where(role => role.Code == "Author").Select(role => role.ContributorRoleId).SingleAsync(Token);
            db.BookContributors.Add(new BookContributor { BookId = withOne.BookId, PersonId = person.PersonId, ContributorRoleId = authorRole, SortOrder = 1 });
            db.BookCategories.Add(new BookCategory { BookId = withOne.BookId, CategoryId = category.CategoryId });
            await db.SaveChangesAsync(Token);
            withOneId = withOne.BookId;
        }
        var withNoneId = await AddLibraryBookAsync(new Book { Title = "Has none", Isbn = "9780000000202" });

        await ImportAsync(new OneBackup(new ParsedBackup
        {
            Books = [FillableBook(1, "Has one", "9780000000201"), FillableBook(2, "Has none", "9780000000202")],
        }));

        var hasOne = await LibraryBookAsync(withOneId);
        Assert.Equal(["Kept Author"], hasOne.Contributors.Select(link => link.Person!.DisplayName));
        Assert.Equal(["Kept category"], hasOne.Categories.Select(link => link.Category!.Name));
        var hasNone = await LibraryBookAsync(withNoneId);
        Assert.Equal(["Anna Säkerhetskopia", "Bo Säkerhetskopia"],
            hasNone.Contributors.OrderBy(link => link.SortOrder).Select(link => link.Person!.DisplayName));
        Assert.Equal(["Backup category"], hasNone.Categories.Select(link => link.Category!.Name));
    }

    [Fact]
    public async Task FillingIn_AddsImages_OnlyOfATypeTheBookHasNoneOf()
    {
        SkipUnlessAvailable();
        var withCoverId = await AddLibraryBookAsync(new Book { Title = "Has a cover", Isbn = "9780000000301" });
        await using (var db = await Factory.CreateDbContextAsync(Token))
        {
            db.BookImages.Add(new BookImage
            {
                BookId = withCoverId, ImageData = SomeImage, MimeType = "image/png", IsPrimary = true, BookImageTypeId = 0, Added = EnteredDay,
            });
            await db.SaveChangesAsync(Token);
        }
        var withNoneId = await AddLibraryBookAsync(new Book { Title = "Has no image", Isbn = "9780000000302" });

        await ImportAsync(new OneBackup(new ParsedBackup
        {
            Books =
            [
                new ParsedBook { RowKey = 301, Title = "Has a cover", Isbn = "9780000000301" },
                new ParsedBook { RowKey = 302, Title = "Has no image", Isbn = "9780000000302" },
            ],
            FullImagesByRowKey = new() { [301] = [(0, SomeImage)], [302] = [(0, SomeImage)] },
            ThumbImagesByRowKey = new() { [301] = [(0, SomeImage)], [302] = [(0, SomeImage)] },
        }));

        var hasCover = (await LibraryBookAsync(withCoverId)).Images.ToList();
        Assert.Single(hasCover, image => image.BookImageTypeId == 0);
        Assert.Single(hasCover, image => image.BookImageTypeId == 1);
        Assert.Single(hasCover, image => image.IsPrimary);
        var hadNone = (await LibraryBookAsync(withNoneId)).Images.ToList();
        Assert.True(Assert.Single(hadNone, image => image.BookImageTypeId == 0).IsPrimary);
        Assert.Single(hadNone, image => image.BookImageTypeId == 1);
    }

    [Fact]
    public async Task FillingIn_GivesVolumesAndLoansToAMatchedBookWithNone_AndASecondImportGivesNothing()
    {
        SkipUnlessAvailable();
        await AddLibraryBookAsync(new Book { Title = "Already here", Isbn = BookWithRealVolumeIsbn });
        await AddLibraryBookAsync(new Book { Title = "Lent and already here", Isbn = FirstLentIsbn });

        var first = await ImportFixtureAsync();
        var second = await ImportFixtureAsync();

        var fields = Listed(first.Fills).Select(fill => fill.Field).ToArray();
        Assert.Contains(ImportFillField.Volumes, fields);
        Assert.Contains(ImportFillField.Loans, fields);
        Assert.DoesNotContain(second.Fills ?? [], fill => fill.Field is ImportFillField.Volumes or ImportFillField.Loans);
        Assert.Empty(Listed(second.Fills));
    }

    [Fact]
    public async Task FillingIn_GivesALibraryBookWithOnlyThumbnails_TheBackupsThumbnailsAsCovers_Once()
    {
        SkipUnlessAvailable();
        var bookId = await AddLibraryBookAsync(new Book { Title = "Already here", Isbn = BookWithRealVolumeIsbn });
        await using (var db = await Factory.CreateDbContextAsync(Token))
        {
            db.BookImages.Add(new BookImage
            {
                BookId = bookId, ImageData = SomeImage, MimeType = "image/png", IsPrimary = false, BookImageTypeId = 1, DisplayOrder = 1000, Added = EnteredDay,
            });
            await db.SaveChangesAsync(Token);
        }
        var service = new ImportService(Factory, new ReaderwareBackupParser(), new Policy("FillMissing"),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<ImportService>.Instance);

        var preview = await service.PreviewAsync(FixtureFolder, await CollectionIdAsync(), Token);
        var first = await ImportFixtureAsync();
        var second = await ImportFixtureAsync();

        var covers = Assert.Single(preview.Fills!, fill => fill.Book == "1" && fill.Field == ImportFillField.CoverImages);
        Assert.Equal("2", Flat(covers));
        Assert.DoesNotContain(preview.Fills!, fill => fill.Book == "1" && fill.Field == ImportFillField.Thumbnails);
        Assert.Equal(Listed(preview.Fills), Listed(first.Fills));
        var images = (await LibraryBookAsync(bookId)).Images.OrderBy(image => image.BookImageTypeId).ThenBy(image => image.DisplayOrder).ToList();
        Assert.Equal([0, 0, 1], images.Select(image => image.BookImageTypeId));
        Assert.Equal([true, false, false], images.Select(image => image.IsPrimary));
        Assert.Equal(SomeImage, images[2].ImageData);
        Assert.DoesNotContain(second.Fills ?? [], fill => fill.Book == "1");
        Assert.Equal(3, (await LibraryBookAsync(bookId)).Images.Count);
    }

    [Fact]
    public async Task ABookWhoseIsbnTheUserCorrected_IsFoundByTitleAndDay_AndKeepsItsIsbn()
    {
        SkipUnlessAvailable();
        var bookId = await AddLibraryBookAsync(new Book { Title = "Corrected", Isbn = "9780000000402" });

        var result = await ImportAsync(new OneBackup(new ParsedBackup
        {
            Books = [new ParsedBook { RowKey = 1, Title = "Corrected", Isbn = "9780000000401", DateEntered = EnteredDay, Keywords = "filled" }],
        }));

        Assert.Equal(0, result.Imported);
        await using var db = await Factory.CreateDbContextAsync(Token);
        var book = await db.Books.SingleAsync(Token);
        Assert.Equal((bookId, "9780000000402", "filled"), (book.BookId, book.Isbn, book.Keywords));
    }

    [Fact]
    public async Task ThePreview_ListsExactlyWhatTheImportThenFills_AndWritesNothing()
    {
        SkipUnlessAvailable();
        var parsed = await new ReaderwareBackupParser().ParseAsync(FixtureFolder, Token);
        var modelled = parsed.Books.Single(book => book.Title == ModelledBookTitle);
        await AddLibraryBookAsync(new Book
        {
            Title = modelled.Title, Isbn = modelled.Isbn, Added = modelled.DateEntered ?? EnteredDay, Subtitle = "My subtitle",
        });
        await AddLibraryBookAsync(new Book { Title = "Already here", Isbn = BookWithRealVolumeIsbn });
        await AddLibraryBookAsync(new Book { Title = "Lent and already here", Isbn = FirstLentIsbn });

        async Task<int[]> CountsAsync()
        {
            await using var db = await Factory.CreateDbContextAsync(Token);
            return
            [
                await db.Books.CountAsync(Token), await db.People.CountAsync(Token), await db.Publishers.CountAsync(Token),
                await db.Categories.CountAsync(Token), await db.BookContributors.CountAsync(Token), await db.BookImages.CountAsync(Token),
                await db.BookVolumes.CountAsync(Token), await db.Borrowers.CountAsync(Token), await db.Loans.CountAsync(Token),
                await db.Books.CountAsync(book => book.Keywords != null, Token),
            ];
        }

        var service = new ImportService(Factory, new ReaderwareBackupParser(), new Policy("FillMissing"),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<ImportService>.Instance);
        var countsBefore = await CountsAsync();
        var preview = await service.PreviewAsync(FixtureFolder, await CollectionIdAsync(), Token);
        Assert.Equal(countsBefore, await CountsAsync());

        var result = await ImportFixtureAsync();

        Assert.Equal(3, preview.MatchedBookCount);
        Assert.NotEmpty(Listed(preview.Fills));
        Assert.Equal(Listed(preview.Fills), Listed(result.Fills));
        Assert.DoesNotContain(Listed(result.Fills), fill => fill.Field == ImportFillField.Subtitle && fill.Book == ModelledBookTitle);
    }

    [Fact]
    public async Task ThePreview_NamesExactlyTheBooksTheImportThenAdds()
    {
        SkipUnlessAvailable();
        await AddLibraryBookAsync(new Book { Title = "Here by ISBN", Isbn = "9780000000501" });
        await AddLibraryBookAsync(new Book { Title = "Here by title and day" });
        var backup = new OneBackup(new ParsedBackup
        {
            Books =
            [
                new ParsedBook { RowKey = 1, Title = "Here by ISBN", Isbn = "9780000000501" },
                new ParsedBook { RowKey = 2, Title = "Here by title and day", DateEntered = EnteredDay },
                new ParsedBook { RowKey = 3, Title = "New with an ISBN", Isbn = "9780000000502" },
                new ParsedBook { RowKey = 4, Title = "The same ISBN again", Isbn = "9780000000502" },
                new ParsedBook { RowKey = 5, Title = "New without an ISBN", DateEntered = EnteredDay },
            ],
        });
        var service = new ImportService(Factory, backup, new Policy("FillMissing"),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<ImportService>.Instance);

        var preview = await service.PreviewAsync("backup", await CollectionIdAsync(), Token);
        var result = await ImportAsync(backup);

        Assert.Equal(2, preview.MatchedBookCount);
        Assert.Equal(
            [new ImportBookRow("Here by ISBN", "9780000000501", null), new ImportBookRow("Here by title and day", null, null)],
            preview.MatchedBooks);
        Assert.Equal(
            [new ImportBookRow("New with an ISBN", "9780000000502", null), new ImportBookRow("New without an ISBN", null, null)],
            preview.NewBooks);
        Assert.Equal(preview.NewBooks!.Count, result.Imported);
        await using var db = await Factory.CreateDbContextAsync(Token);
        Assert.Equal(4, await db.Books.CountAsync(Token));
    }

    [Fact]
    public async Task AddingNewBooksOnly_LeavesAMatchedBookAsItIs_ButBringsItsLoans()
    {
        SkipUnlessAvailable();
        var volumeBookId = await AddLibraryBookAsync(new Book { Title = "Already here", Isbn = BookWithRealVolumeIsbn });
        var lentBookId = await AddLibraryBookAsync(new Book { Title = "Lent and already here", Isbn = FirstLentIsbn });

        var result = await ImportFixtureAsync(policy: "AddNewOnly");

        Assert.Equal(0, result.Updated);
        await using var db = await Factory.CreateDbContextAsync(Token);
        foreach (var bookId in new[] { volumeBookId, lentBookId })
        {
            var book = await db.Books.SingleAsync(candidate => candidate.BookId == bookId, Token);
            Assert.Equal(EnteredDay, book.Updated);
            Assert.False(await db.BookContributors.AnyAsync(link => link.BookId == bookId, Token));
            Assert.False(await db.BookImages.AnyAsync(image => image.BookId == bookId, Token));
        }
        Assert.False(await db.BookVolumes.AnyAsync(volume => volume.BookId == volumeBookId, Token));
        Assert.True(await db.Loans.AnyAsync(loan => loan.BookId == lentBookId, Token));
        Assert.All(Listed(result.Fills), fill => Assert.Equal(ImportFillField.Loans, fill.Field));
    }
}
