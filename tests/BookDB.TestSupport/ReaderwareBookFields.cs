using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using BookDB.Data.DbContexts;
using BookDB.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BookDB.TestSupport;

/// <summary>
/// The book fields brought across from Readerware that have no older neighbour carrying them, set to values each
/// engine must keep exactly, for the backup, restore and move round-trips to check.
/// </summary>
internal static class ReaderwareBookFields
{
    public const string CoverConditionName = "Jacket worn at the spine";
    private static readonly DateTime SaleDate = new(2019, 6, 1, 0, 0, 0, DateTimeKind.Utc);

    public static void Fill(Book book)
    {
        book.Barcode = "9789100123456 52995";
        book.UserNumber = "A-0017";
        book.CoverCondition = new Condition { Name = CoverConditionName };
        book.SalePrice = 125.50m;
        book.SalePriceCurrency = "SEK";
        book.SaleDate = SaleDate;
        book.BuyerWaiting = true;
        book.Weight = 7.8m;
        book.WeightUnit = "oz";
        book.LexileLevel = "AD590L";
    }

    public static async Task AssertCarriedAsync(BookDbContext db, Book book, CancellationToken cancellationToken)
    {
        Assert.Equal("9789100123456 52995", book.Barcode);
        Assert.Equal("A-0017", book.UserNumber);
        Assert.Equal(125.50m, book.SalePrice);
        Assert.Equal("SEK", book.SalePriceCurrency);
        Assert.Equal(SaleDate, book.SaleDate);
        Assert.Equal(DateTimeKind.Utc, book.SaleDate!.Value.Kind);
        Assert.True(book.BuyerWaiting);
        Assert.Equal(7.8m, book.Weight);
        Assert.Equal("oz", book.WeightUnit);
        Assert.Equal("AD590L", book.LexileLevel);
        Assert.NotNull(book.CoverConditionId);
        var coverCondition = await db.Conditions
            .Where(condition => condition.ConditionId == book.CoverConditionId)
            .Select(condition => condition.Name)
            .SingleAsync(cancellationToken);
        Assert.Equal(CoverConditionName, coverCondition);
    }
}
