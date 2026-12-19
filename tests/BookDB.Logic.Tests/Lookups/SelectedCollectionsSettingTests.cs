using System;
using System.Globalization;
using BookDB.Logic.Lookups;
using BookDB.Models;
using Xunit;

namespace BookDB.Logic.Tests.Lookups;

public sealed class SelectedCollectionsSettingTests : IDisposable
{
    private readonly CultureInfo _previous = CultureInfo.CurrentCulture;

    public void Dispose() => CultureInfo.CurrentCulture = _previous;

    [Theory]
    [InlineData("sv", "en")]
    [InlineData("en", "sv")]
    [InlineData("sv", "de")]
    public void AChoiceStoredInOneLanguage_IsReadWholeInAnother(string writtenIn, string readIn)
    {
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(writtenIn);
        var stored = SelectedCollectionsSetting.Format([1, 23, CollectionFilter.Uncategorized]);
        Assert.Equal("1,23,-1", stored);

        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(readIn);
        Assert.True(SelectedCollectionsSetting.Parse(stored).SetEquals([1, 23, CollectionFilter.Uncategorized]));
    }

    [Fact]
    public void AChoiceAlreadyStoredWithTheSwedishMinus_KeepsTheUncategorizedBooks()
    {
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en");
        Assert.True(SelectedCollectionsSetting.Parse("1,2,\u22121").SetEquals([1, 2, CollectionFilter.Uncategorized]));
    }

    [Fact]
    public void WhatIsNoCollection_IsLeftOut()
        => Assert.True(SelectedCollectionsSetting.Parse("0,-7,x,,4").SetEquals([4]));
}
