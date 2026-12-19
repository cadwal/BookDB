using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using BookDB.Logic.Import;
using Xunit;

namespace BookDB.Logic.Tests.Import;

public sealed class ReaderwareWeightTests
{
    [Theory]
    [InlineData("7.8 ounces", "7.8", "oz")]
    [InlineData("1 ounce", "1", "oz")]
    [InlineData("12 oz", "12", "oz")]
    [InlineData("2.8 pounds", "2.8", "lb")]
    [InlineData("1 pound", "1", "lb")]
    [InlineData("3 lbs", "3", "lb")]
    [InlineData("350 g", "350", "g")]
    [InlineData("350g", "350", "g")]
    [InlineData("500 grams", "500", "g")]
    [InlineData("1.2 kg", "1.2", "kg")]
    [InlineData("2 Kilograms", "2", "kg")]
    [InlineData("  7.8   OUNCES ", "7.8", "oz")]
    public void ANumberAndAKnownUnit_ComeAcrossAsBoth(string text, string weight, string unit)
    {
        var parsed = ReaderwareWeight.Parse(text);

        Assert.Equal(decimal.Parse(weight, System.Globalization.CultureInfo.InvariantCulture), parsed.Weight);
        Assert.Equal(unit, parsed.Unit);
    }

    [Fact]
    public void ABareNumber_ComesAcrossWithNoUnit()
    {
        Assert.Equal((0.35m, (string?)null), ReaderwareWeight.Parse("0.35"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("7.8 stone")]
    [InlineData("heavy")]
    [InlineData("ounces")]
    [InlineData("7,8 ounces")]
    public void EmptyText_AnUnknownUnit_OrNoNumber_LeaveTheWeightEmpty(string? text)
    {
        Assert.Equal(((decimal?)null, (string?)null), ReaderwareWeight.Parse(text));
    }

    [Fact]
    public async Task TheFixturesModelledBook_ComesAcrossInPounds()
    {
        var folder = Path.Combine(AppContext.BaseDirectory, "TestData", "ReaderwareLoans");

        var backup = await new ReaderwareBackupParser().ParseAsync(folder, TestContext.Current.CancellationToken);

        var book = backup.Books.Single(book => book.RowKey == 900);
        Assert.Equal(2.8m, book.Weight);
        Assert.Equal("lb", book.WeightUnit);
    }
}
