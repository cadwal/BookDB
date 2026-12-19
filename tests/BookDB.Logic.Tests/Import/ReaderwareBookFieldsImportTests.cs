using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using BookDB.Data.DbContexts;
using BookDB.Data.Sqlite;
using BookDB.Logic.Import;
using BookDB.Logic.Lookups;
using BookDB.Models.Entities;
using BookDB.TestSupport;
using DbUp;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace BookDB.Logic.Tests.Import;

/// <summary>
/// The book fields Readerware keeps beyond the common ones, from the fixture through the parser and the import into a
/// SQLite library: signed, barcode, user number, cover condition, sale price, sale date, buyer waiting and the date a
/// book was last updated.
/// </summary>
public sealed class ReaderwareBookFieldsImportTests : IDisposable
{
    private static readonly string FixtureFolder = Path.Combine(AppContext.BaseDirectory, "TestData", "ReaderwareLoans");

    private readonly string _dbPath = Path.Combine(TestTemp.Root, $"bookdb_book_fields_{Guid.NewGuid():N}.db");
    private readonly TestBookDbContextFactory _factory;

    public ReaderwareBookFieldsImportTests()
    {
        var connectionString = $"Data Source={_dbPath}";
        var upgrader = SqliteExtensions.SqliteDatabase(DeployChanges.To, connectionString)
            .WithScriptsEmbeddedInAssembly(
                Assembly.GetAssembly(typeof(SqliteDbUpRunner))!,
                name => name.Contains(".Migrations."))
            .LogToNowhere()
            .Build();
        var result = upgrader.PerformUpgrade();
        if (!result.Successful)
            throw new InvalidOperationException($"DbUp migration failed: {result.Error}");

        var options = new DbContextOptionsBuilder<BookDbContext>()
            .UseBookDbSqlite(connectionString)
            .UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking)
            .Options;
        _factory = new TestBookDbContextFactory(options);
    }

    public void Dispose() => SqliteTestDatabase.Delete(_dbPath);

    private sealed class FixedPolicy(string policy) : ISettingsService
    {
        public Task<string?> GetAsync(string key, System.Threading.CancellationToken ct = default) =>
            Task.FromResult<string?>(key == "Import.OverwritePolicy" ? policy : null);

        public Task SetAsync(string key, string? value, System.Threading.CancellationToken ct = default) => Task.CompletedTask;
    }

    private ImportService Importer(IBackupParser parser, string policy = "Skip") =>
        new(_factory, parser, new FixedPolicy(policy), NullLogger<ImportService>.Instance);

    private async Task<Book> ImportedFixtureBookAsync(int rowKey)
    {
        var ct = TestContext.Current.CancellationToken;
        var parsed = await new ReaderwareBackupParser().ParseAsync(FixtureFolder, ct);
        var title = parsed.Books.Single(book => book.RowKey == rowKey).Title;
        await Importer(new ReaderwareBackupParser()).ImportAsync(FixtureFolder, collectionId: 1, cancellationToken: ct);

        await using var db = await _factory.CreateDbContextAsync(ct);
        return await db.Books.Include(book => book.CoverCondition).SingleAsync(book => book.Title == title, ct);
    }

    [Fact]
    public async Task ABookWhoseSignedKeyIsAboveZero_ImportsSigned()
    {
        var signed = await ImportedFixtureBookAsync(118);
        var unsigned = await ImportedFixtureBookAsync(109);

        Assert.True(signed.Signed);
        Assert.False(unsigned.Signed);
    }

    [Fact]
    public async Task TheFixturesSignedBook_RaisesNoWarningForItsSignedEntry()
    {
        var parsed = await new ReaderwareBackupParser().ParseAsync(FixtureFolder, TestContext.Current.CancellationToken);

        Assert.DoesNotContain(parsed.Warnings, message => message.Field == "SIGNED");
        Assert.DoesNotContain(parsed.Warnings, message => message.Kind == ImportMessageKind.UnreadableValue);
    }

    [Fact]
    public async Task ABooksCoverCondition_ComesAcrossThroughTheConditionList()
    {
        var book = await ImportedFixtureBookAsync(118);

        Assert.NotNull(book.CoverConditionId);
        Assert.Equal("1", book.CoverCondition!.Name);
        Assert.Equal(book.ConditionId, book.CoverConditionId);
    }

    [Fact]
    public async Task TheModelledBook_BringsAcrossEveryOneOfTheFields()
    {
        var book = await ImportedFixtureBookAsync(900);

        Assert.Equal("7391234567890", book.Barcode);
        Assert.Equal("42", book.UserNumber);
        Assert.Equal(120.00m, book.SalePrice);
        Assert.Equal("SEK", book.SalePriceCurrency);
        Assert.Equal(new DateTime(2026, 9, 1), book.SaleDate);
        Assert.True(book.BuyerWaiting);
    }

    [Fact]
    public async Task ABookNeverSold_HasNoSalePriceOrCurrency()
    {
        var book = await ImportedFixtureBookAsync(109);

        Assert.Null(book.SalePrice);
        Assert.Null(book.SalePriceCurrency);
        Assert.Null(book.SaleDate);
        Assert.False(book.BuyerWaiting);
        Assert.Null(book.Barcode);
        Assert.Null(book.UserNumber);
        Assert.Null(book.CoverConditionId);
    }

    [Fact]
    public async Task UpdatedIsReaderwaresLastUpdatedDate_NotTheTimeOfTheImport()
    {
        var modelled = await ImportedFixtureBookAsync(900);
        var observed = await ImportedFixtureBookAsync(109);

        Assert.Equal(new DateTime(2026, 9, 10), modelled.Updated);
        Assert.Equal(new DateTime(2026, 10, 8), observed.Updated);
    }

    [Fact]
    public async Task ABookWithoutALastUpdatedDate_IsUpdatedWhenItIsImported()
    {
        var before = DateTime.UtcNow.AddMinutes(-1);
        var backup = new ParsedBackup { Books = [new ParsedBook { RowKey = 1, Title = "Undated", Isbn = "978-UNDATED" }] };

        await Importer(new MockBackupParser(backup)).ImportAsync("mock-path", 1, cancellationToken: TestContext.Current.CancellationToken);

        await using var db = await _factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        Assert.True((await db.Books.SingleAsync(TestContext.Current.CancellationToken)).Updated > before);
    }

    private static ParsedBook ModelledBook(string isbn) => new()
    {
        RowKey = 1,
        Title = "Merge Target",
        Isbn = isbn,
        Barcode = "123",
        UserNumber = "7",
        SalePrice = 9.5m,
        CurrencySymbol = "SEK",
        SaleDate = new DateTime(2026, 1, 2),
        BuyerWaiting = true,
        CoverConditionName = "Fine",
    };

    private async Task SeedAsync(Book book)
    {
        await using var db = await _factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        book.Added = DateTime.UtcNow;
        book.Updated = DateTime.UtcNow;
        db.Books.Add(book);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task AFillInMerge_FillsTheEmptyFieldsAndKeepsTheFilledOnes()
    {
        await SeedAsync(new Book { Title = "Merge Target", Isbn = "978-FILL", Barcode = "kept", SalePrice = 1m, SalePriceCurrency = "EUR" });
        var backup = new ParsedBackup { Books = [ModelledBook("978-FILL")] };

        var result = await Importer(new MockBackupParser(backup)).ImportAsync("mock-path", 1, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(1, result.Updated);
        await using var db = await _factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        var book = await db.Books.SingleAsync(TestContext.Current.CancellationToken);
        Assert.Equal("kept", book.Barcode);
        Assert.Equal(1m, book.SalePrice);
        Assert.Equal("EUR", book.SalePriceCurrency);
        Assert.Equal("7", book.UserNumber);
        Assert.Equal(new DateTime(2026, 1, 2), book.SaleDate);
        Assert.True(book.BuyerWaiting);
        Assert.NotNull(book.CoverConditionId);
    }

    [Fact]
    public async Task AnOverwriteMerge_ReplacesTheFieldsTheBackupHolds()
    {
        await SeedAsync(new Book { Title = "Merge Target", Isbn = "978-OVER", Barcode = "old", SalePrice = 1m, SalePriceCurrency = "EUR" });
        var backup = new ParsedBackup { Books = [ModelledBook("978-OVER")] };

        await Importer(new MockBackupParser(backup), "Overwrite").ImportAsync("mock-path", 1, cancellationToken: TestContext.Current.CancellationToken);

        await using var db = await _factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
        var book = await db.Books.SingleAsync(TestContext.Current.CancellationToken);
        Assert.Equal("123", book.Barcode);
        Assert.Equal(9.5m, book.SalePrice);
        Assert.Equal("SEK", book.SalePriceCurrency);
        Assert.True(book.BuyerWaiting);
    }

    private static string TempFolderWithBook(string[] cells, string? signedListEntry)
    {
        var folder = Path.Combine(TestTemp.Root, $"rw_fields_{Guid.NewGuid():N}");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "DBCATALOG40"), "");
        if (signedListEntry is not null)
            File.WriteAllText(Path.Combine(folder, "SIGNED_LIST"), $"ROWKEY,LISTITEM\r\n1,{signedListEntry}", Encoding.BigEndianUnicode);
        var header = ReaderwareTestRows.Header;
        File.WriteAllBytes(Path.Combine(folder, "READERWARE"), Encoding.BigEndianUnicode.GetBytes(header + "\r\n" + string.Join(",", cells)));
        return folder;
    }

    [Fact]
    public async Task ASignedListEntryOtherThanSigned_IsNamedAndTheBookIsStillSigned()
    {
        var cells = ReaderwareTestRows.Cells(rowKey: 5, title: "Dedicated Copy");
        cells[ReaderwareTestRows.Index("SIGNED")] = "1";
        var folder = TempFolderWithBook(cells, "Autographed by the author");
        try
        {
            var parsed = await new ReaderwareBackupParser().ParseAsync(folder, TestContext.Current.CancellationToken);

            Assert.True(Assert.Single(parsed.Books).Signed);
            Assert.Equal(
                new ImportMessage(ImportMessageKind.UnmappedValue, Book: "Dedicated Copy", Field: "SIGNED", Value: "Autographed by the author"),
                Assert.Single(parsed.Warnings));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Theory]
    [InlineData("SALE_PRICE", "cheap")]
    [InlineData("SALE_DATE", "someday")]
    [InlineData("DATE_LAST_UPDATED", "yesterday-ish")]
    public async Task AnUnreadableSaleOrUpdateValue_IsNamedAndTakesNoValue(string column, string text)
    {
        var cells = ReaderwareTestRows.Cells(rowKey: 5, title: "Odd Sale");
        cells[ReaderwareTestRows.Index(column)] = text;
        var folder = TempFolderWithBook(cells, signedListEntry: null);
        try
        {
            var parsed = await new ReaderwareBackupParser().ParseAsync(folder, TestContext.Current.CancellationToken);

            var book = Assert.Single(parsed.Books);
            Assert.Null(book.SalePrice);
            Assert.Null(book.SaleDate);
            Assert.Null(book.DateLastUpdated);
            Assert.Equal(
                new ImportMessage(ImportMessageKind.UnreadableValue, Book: "Odd Sale", Field: column, Value: text),
                Assert.Single(parsed.Warnings));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public async Task AZeroSalePriceBesideASaleDate_IsKeptAsASaleForNothing()
    {
        var cells = ReaderwareTestRows.Cells(rowKey: 5, title: "Given Away");
        cells[ReaderwareTestRows.Index("SALE_DATE")] = "2026-03-04";
        var folder = TempFolderWithBook(cells, signedListEntry: null);
        try
        {
            var parsed = await new ReaderwareBackupParser().ParseAsync(folder, TestContext.Current.CancellationToken);

            var book = Assert.Single(parsed.Books);
            Assert.Equal(0m, book.SalePrice);
            Assert.Equal("$", book.CurrencySymbol);
            Assert.Null(book.SalePriceCurrency);
            Assert.Equal(new DateTime(2026, 3, 4), book.SaleDate);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public async Task AZeroItemValueBesideAValuationDate_IsKeptAsAValuationAtNothing()
    {
        var cells = ReaderwareTestRows.Cells(rowKey: 5, title: "Valued At Nothing");
        cells[ReaderwareTestRows.Index("ITEM_VALUE")] = "0.00";
        cells[ReaderwareTestRows.Index("VALUATION_DATE")] = "2026-03-04";
        var folder = TempFolderWithBook(cells, signedListEntry: null);
        try
        {
            var parsed = await new ReaderwareBackupParser().ParseAsync(folder, TestContext.Current.CancellationToken);

            var book = Assert.Single(parsed.Books);
            Assert.Equal(0m, book.ItemValue);
            Assert.Equal(new DateTime(2026, 3, 4), book.ValuationDate);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Theory]
    [InlineData("0.00", null)]
    [InlineData("0", null)]
    [InlineData("0.01", "0.01")]
    public async Task AZeroPurchaseOrListPrice_IsNoPrice_AndAnyOtherIsKept(string written, string? expected)
    {
        var cells = ReaderwareTestRows.Cells(rowKey: 5, title: "Priced");
        cells[ReaderwareTestRows.Index("PURCHASE_PRICE")] = written;
        cells[ReaderwareTestRows.Index("LIST_PRICE")] = written;
        var folder = TempFolderWithBook(cells, signedListEntry: null);
        try
        {
            var parsed = await new ReaderwareBackupParser().ParseAsync(folder, TestContext.Current.CancellationToken);

            var book = Assert.Single(parsed.Books);
            var price = expected is null ? (decimal?)null : decimal.Parse(expected, System.Globalization.CultureInfo.InvariantCulture);
            Assert.Equal((price, price), (book.PurchasePrice, book.ListPrice));
            Assert.Empty(parsed.Warnings);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Theory]
    [InlineData("0.00", "0", null)]
    [InlineData("0", "0", null)]
    [InlineData("0.01", "1", 1)]
    public async Task AZeroItemValueAmazonPriceOrSalesRank_IsNone_AndAZeroCountIsKept(string value, string rank, int? expectedRank)
    {
        var cells = ReaderwareTestRows.Cells(rowKey: 5, title: "Valued");
        foreach (var column in new[] { "ITEM_VALUE", "NEW_VALUE", "USED_VALUE", "COLLECTIBLE_VALUE" })
            cells[ReaderwareTestRows.Index(column)] = value;
        foreach (var column in new[] { "NEW_COUNT", "USED_COUNT", "COLLECTIBLE_COUNT" })
            cells[ReaderwareTestRows.Index(column)] = "0";
        cells[ReaderwareTestRows.Index("SALES_RANK")] = rank;
        var folder = TempFolderWithBook(cells, signedListEntry: null);
        try
        {
            var parsed = await new ReaderwareBackupParser().ParseAsync(folder, TestContext.Current.CancellationToken);

            var book = Assert.Single(parsed.Books);
            var expected = expectedRank is null ? (decimal?)null : 0.01m;
            Assert.Equal(
                (expected, expected, expected, expected),
                (book.ItemValue, book.AmazonNewValue, book.AmazonUsedValue, book.AmazonCollectibleValue));
            Assert.Equal(expectedRank, book.SalesRank);
            Assert.Equal((0, 0, 0), (book.AmazonNewCount, book.AmazonUsedCount, book.AmazonCollectibleCount));
            Assert.Empty(parsed.Warnings);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public async Task ABookWhoseOnlyPricesAreZeros_IsNotPriced_SoItsSymbolAsksNothing()
    {
        var cells = ReaderwareTestRows.Cells(rowKey: 5, title: "Never Priced");
        cells[ReaderwareTestRows.Index("PURCHASE_PRICE")] = "0.00";
        cells[ReaderwareTestRows.Index("LIST_PRICE")] = "0.00";
        var folder = TempFolderWithBook(cells, signedListEntry: null);
        try
        {
            var parsed = await new ReaderwareBackupParser().ParseAsync(folder, TestContext.Current.CancellationToken);

            Assert.Empty(ImportCurrencies.Rows(parsed.Books, "SEK"));
            ImportCurrencies.Apply(parsed.Books, new Dictionary<string, string> { ["$"] = "USD" });
            var book = Assert.Single(parsed.Books);
            Assert.Equal(((string?)null, (string?)null, (string?)null), (book.PurchaseCurrency, book.ListPriceCurrency, book.SalePriceCurrency));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
