using System;
using System.Linq;
using BookDB.Desktop.Books;
using BookDB.Models.Enums;
using Xunit;

namespace BookDB.Desktop.Tests.Books;

public sealed class WeightUnitOptionTests
{
    [Fact]
    public void EveryUnit_IsOffered_WithItsOwnCodeAndAWord()
    {
        var options = WeightUnitOption.Create();

        Assert.Null(options[0].Code);
        var units = options.Skip(1).ToList();
        Assert.Equal(Enum.GetValues<WeightUnit>().Length, units.Count);
        Assert.Equal(units.Count, units.Select(option => option.Code).Distinct().Count());
        Assert.All(units, option =>
        {
            Assert.True(WeightUnitCode.TryParse(option.Code, out var unit));
            Assert.Equal(WeightUnitOption.Describe(unit.Value), option.Label);
            Assert.False(string.IsNullOrWhiteSpace(option.Label));
        });
    }
}
