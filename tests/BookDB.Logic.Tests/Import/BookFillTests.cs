using System;
using BookDB.Logic.Import;
using BookDB.Models.Entities;
using Xunit;

namespace BookDB.Logic.Tests.Import;

public class BookFillTests
{
    [Fact]
    public void FillsNullFields()
    {
        var existing = new Book { Title = "Existing", Subtitle = null };
        var imported = new Book { Title = "Imported", Subtitle = "New Sub" };
        var filled = BookFill.FillEmpty(existing, imported);
        Assert.NotEmpty(filled);
        Assert.Equal("New Sub", existing.Subtitle);
        Assert.Equal("Existing", existing.Title); // Title not in FillEmpty list
    }

    [Fact]
    public void NeverOverwritesExistingFields()
    {
        var existing = new Book { Title = "Existing", Subtitle = "Existing Sub" };
        var imported = new Book { Title = "Imported", Subtitle = "New Sub" };
        BookFill.FillEmpty(existing, imported);
        Assert.Equal("Existing Sub", existing.Subtitle);
    }

    [Fact]
    public void ReturnsNothingWhenNothingWasFilled()
    {
        var existing = new Book { Title = "X", Subtitle = "Y", Keywords = "k" };
        var imported = new Book { Title = "X", Subtitle = "Z", Keywords = "new" };
        var filled = BookFill.FillEmpty(existing, imported);
        Assert.Empty(filled);
    }

    [Fact]
    public void ReturnsWhatItFilled()
    {
        var existing = new Book { Title = "X", Keywords = null };
        var imported = new Book { Title = "X", Keywords = "sci-fi" };
        var filled = BookFill.FillEmpty(existing, imported);
        Assert.NotEmpty(filled);
        Assert.Equal("sci-fi", existing.Keywords);
    }

    [Fact]
    public void FillsNullContributors()
    {
        // FillEmpty handles Book-level fields; AltTitle and AmazonAsin are import-specific
        var existing = new Book { Title = "X", AltTitle = null, AmazonAsin = null };
        var imported = new Book { Title = "X", AltTitle = "Alt", AmazonAsin = "B001XXXX" };
        var filled = BookFill.FillEmpty(existing, imported);
        Assert.NotEmpty(filled);
        Assert.Equal("Alt", existing.AltTitle);
        Assert.Equal("B001XXXX", existing.AmazonAsin);
    }

    [Fact]
    public void NewBookFields_MergesWhenExistingNull()
    {
        var existing = new Book { Title = "Existing" };
        var imported = new Book
        {
            Title = "Imported",
            Issn = "0001-4966",
            Lccn = "2020012345",
            DeweyDecimal = "823.914",
            CallNumber = "PR6068.O93",
            Dimensions = "21 x 14 cm",
            Weight = 0.35m,
            ItemValue = 25.00m,
            ValuationDate = new DateTime(2024, 1, 15),
            AmazonNewValue = 19.99m,
            AmazonUsedValue = 5.50m,
            AmazonCollectibleValue = 45.00m,
            AmazonNewCount = 12,
            AmazonUsedCount = 8,
            AmazonCollectibleCount = 3,
            SalesRank = 54321,
            LexileLevel = "890",
        };

        var filled = BookFill.FillEmpty(existing, imported);

        Assert.NotEmpty(filled);
        Assert.Equal("0001-4966", existing.Issn);
        Assert.Equal("2020012345", existing.Lccn);
        Assert.Equal("823.914", existing.DeweyDecimal);
        Assert.Equal("PR6068.O93", existing.CallNumber);
        Assert.Equal("21 x 14 cm", existing.Dimensions);
        Assert.Equal(0.35m, existing.Weight);
        Assert.Equal(25.00m, existing.ItemValue);
        Assert.Equal(new DateTime(2024, 1, 15), existing.ValuationDate);
        Assert.Equal(19.99m, existing.AmazonNewValue);
        Assert.Equal(5.50m, existing.AmazonUsedValue);
        Assert.Equal(45.00m, existing.AmazonCollectibleValue);
        Assert.Equal(12, existing.AmazonNewCount);
        Assert.Equal(8, existing.AmazonUsedCount);
        Assert.Equal(3, existing.AmazonCollectibleCount);
        Assert.Equal(54321, existing.SalesRank);
        Assert.Equal("890", existing.LexileLevel);
    }

    [Fact]
    public void AWeightFilledIn_BringsItsUnit()
    {
        var existing = new Book { Title = "X" };
        var imported = new Book { Title = "X", Weight = 7.8m, WeightUnit = "oz" };

        Assert.NotEmpty(BookFill.FillEmpty(existing, imported));

        Assert.Equal(7.8m, existing.Weight);
        Assert.Equal("oz", existing.WeightUnit);
    }

    [Fact]
    public void AWeightKept_KeepsItsOwnUnit_EvenNone()
    {
        var existing = new Book { Title = "X", Weight = 300m };
        var imported = new Book { Title = "X", Weight = 7.8m, WeightUnit = "oz" };

        BookFill.FillEmpty(existing, imported);

        Assert.Equal(300m, existing.Weight);
        Assert.Null(existing.WeightUnit);
    }

    [Fact]
    public void APriceFilledIn_BringsItsCurrency_OverOneLeftWithNoPrice()
    {
        var existing = new Book { Title = "X", PurchaseCurrency = "USD", ListPriceCurrency = "USD" };
        var imported = new Book { Title = "X", PurchasePrice = 120m, PurchaseCurrency = "SEK", ListPrice = 150m };

        Assert.Equal([ImportFillField.PurchasePrice, ImportFillField.ListPrice], BookFill.FillEmpty(existing, imported));

        Assert.Equal((120m, "SEK"), (existing.PurchasePrice, existing.PurchaseCurrency));
        Assert.Equal((150m, null), (existing.ListPrice, existing.ListPriceCurrency));
    }

    [Fact]
    public void APriceKept_KeepsItsOwnCurrency_EvenNone()
    {
        var existing = new Book { Title = "X", PurchasePrice = 100m, ListPrice = 110m };
        var imported = new Book { Title = "X", PurchasePrice = 12m, PurchaseCurrency = "USD", ListPrice = 15m, ListPriceCurrency = "USD" };

        Assert.Empty(BookFill.FillEmpty(existing, imported));

        Assert.Equal((null, null), (existing.PurchaseCurrency, existing.ListPriceCurrency));
    }

    [Fact]
    public void APriceOverwritten_TakesTheBackupsCurrency_EvenNone()
    {
        var existing = new Book { Title = "X", PurchasePrice = 100m, PurchaseCurrency = "SEK", ListPrice = 110m, ListPriceCurrency = "SEK" };
        var imported = new Book { Title = "X", PurchasePrice = 12m, PurchaseCurrency = "USD", ListPrice = 15m };

        BookFill.Overwrite(existing, imported);

        Assert.Equal((12m, "USD", 15m, null),
            (existing.PurchasePrice, existing.PurchaseCurrency, existing.ListPrice, existing.ListPriceCurrency));
    }

    [Fact]
    public void NewBookFields_DoesNotOverwriteExisting()
    {
        var existing = new Book
        {
            Title = "Existing",
            Issn = "KEEP-ME",
            Lccn = "KEEP-ME",
            DeweyDecimal = "KEEP-ME",
            CallNumber = "KEEP-ME",
            Dimensions = "KEEP-ME",
            Weight = 1.00m,
            ItemValue = 100.00m,
            ValuationDate = new DateTime(2023, 1, 1),
            AmazonNewValue = 99.00m,
            AmazonUsedValue = 50.00m,
            AmazonCollectibleValue = 150.00m,
            AmazonNewCount = 99,
            AmazonUsedCount = 88,
            AmazonCollectibleCount = 77,
            SalesRank = 99999,
            LexileLevel = "AD590L",
        };
        var imported = new Book
        {
            Title = "Imported",
            Issn = "OVERWRITE",
            Lccn = "OVERWRITE",
            DeweyDecimal = "OVERWRITE",
            CallNumber = "OVERWRITE",
            Dimensions = "OVERWRITE",
            Weight = 0.01m,
            ItemValue = 1.00m,
            ValuationDate = new DateTime(2099, 1, 1),
            AmazonNewValue = 0.01m,
            AmazonUsedValue = 0.01m,
            AmazonCollectibleValue = 0.01m,
            AmazonNewCount = 1,
            AmazonUsedCount = 1,
            AmazonCollectibleCount = 1,
            SalesRank = 1,
            LexileLevel = "710L",
        };

        BookFill.FillEmpty(existing, imported);

        Assert.Equal("KEEP-ME", existing.Issn);
        Assert.Equal("KEEP-ME", existing.Lccn);
        Assert.Equal("KEEP-ME", existing.DeweyDecimal);
        Assert.Equal("KEEP-ME", existing.CallNumber);
        Assert.Equal("KEEP-ME", existing.Dimensions);
        Assert.Equal(1.00m, existing.Weight);
        Assert.Equal(100.00m, existing.ItemValue);
        Assert.Equal(new DateTime(2023, 1, 1), existing.ValuationDate);
        Assert.Equal(99.00m, existing.AmazonNewValue);
        Assert.Equal(50.00m, existing.AmazonUsedValue);
        Assert.Equal(150.00m, existing.AmazonCollectibleValue);
        Assert.Equal(99, existing.AmazonNewCount);
        Assert.Equal(88, existing.AmazonUsedCount);
        Assert.Equal(77, existing.AmazonCollectibleCount);
        Assert.Equal(99999, existing.SalesRank);
        Assert.Equal("AD590L", existing.LexileLevel);
    }
}
