using System;
using System.Globalization;
using BookDB.Desktop.Import;
using BookDB.Desktop.Localization;
using BookDB.Logic.Import;
using Xunit;

namespace BookDB.Desktop.Tests.Import;

/// <summary>
/// Guards the wording of the fills list: every <see cref="ImportFillField"/> has a label, and each kind of value reads
/// as the editor would show it, in the current culture.
/// </summary>
public sealed class ImportFillTextTests
{
    private static ImportFill Fill(ImportFillField field, object value) => new(1, "A book", field, value);

    [Fact]
    public void EveryImportFillField_HasALabel()
    {
        foreach (var field in Enum.GetValues<ImportFillField>())
            Assert.False(string.IsNullOrWhiteSpace(ImportFillText.FieldName(field)), $"ImportFillField.{field} has no label");
    }

    [Fact]
    public void ACountField_IsNamedAfterItsAmount()
    {
        Assert.Equal(string.Format(Resources.ImportFill_Field_Count, Resources.Label_AmazonUsed),
            ImportFillText.FieldName(ImportFillField.AmazonUsedCount));
    }

    [Fact]
    public void EachKindOfValue_ReadsAsTheEditorShowsIt()
    {
        var day = new DateTime(2024, 3, 9);
        Assert.Equal(day.ToString("d", CultureInfo.CurrentCulture), ImportFillText.Value(Fill(ImportFillField.PurchaseDate, day)));
        Assert.Equal(12.5m.ToString(CultureInfo.CurrentCulture), ImportFillText.Value(Fill(ImportFillField.ItemValue, 12.5m)));
        Assert.Equal(12.50m.ToString(CultureInfo.CurrentCulture), ImportFillText.Value(Fill(ImportFillField.ListPrice, new ImportFillQuantity(12.5m, null))));
        Assert.Equal(Resources.ImportFill_Value_Yes, ImportFillText.Value(Fill(ImportFillField.BuyerWaiting, true)));
        Assert.Equal($"{2.8m.ToString(CultureInfo.CurrentCulture)} {Resources.WeightUnit_Pound_Symbol}",
            ImportFillText.Value(Fill(ImportFillField.Weight, new ImportFillQuantity(2.8m, "lb"))));
        Assert.Equal($"{1m.ToString(CultureInfo.CurrentCulture)} {Resources.WeightUnit_Kilogram_Symbol}",
            ImportFillText.Value(Fill(ImportFillField.Weight, new ImportFillQuantity(1m, "kg"))));
        Assert.Equal($"{4.00m.ToString(CultureInfo.CurrentCulture)} SEK",
            ImportFillText.Value(Fill(ImportFillField.SalePrice, new ImportFillQuantity(4m, "SEK"))));
        // More decimals than the currency's are kept, never rounded away.
        Assert.Equal($"{12.345m.ToString(CultureInfo.CurrentCulture)} SEK",
            ImportFillText.Value(Fill(ImportFillField.SalePrice, new ImportFillQuantity(12.345m, "SEK"))));
        Assert.Equal($"{1200m.ToString(CultureInfo.CurrentCulture)} JPY",
            ImportFillText.Value(Fill(ImportFillField.PurchasePrice, new ImportFillQuantity(1200.00m, "JPY"))));
        Assert.Equal("Anna; Bo", ImportFillText.Value(Fill(ImportFillField.Contributors, new[] { "Anna", "Bo" })));
        Assert.Equal(string.Format(CultureInfo.CurrentCulture, Resources.ImportFill_Value_Contents, 1, 3),
            ImportFillText.Value(Fill(ImportFillField.Volumes, new ImportFillContents(1, 3))));
    }

    [Theory]
    [InlineData(ImportFillField.CoverImages, 1)]
    [InlineData(ImportFillField.CoverImages, 2)]
    [InlineData(ImportFillField.Thumbnails, 1)]
    [InlineData(ImportFillField.Thumbnails, 3)]
    public void AnImageFill_ReadsAsACountOfImages_InTheLanguagesPluralForm(ImportFillField field, int count)
    {
        var expected = string.Format(CultureInfo.CurrentCulture,
            CountedText.Pick(count, Resources.ImportFill_Value_Images_One, Resources.ImportFill_Value_Images_Other), count);

        Assert.Equal(expected, ImportFillText.Value(Fill(field, count)));
    }

    [Fact]
    public void ANumberThatIsNoImageCount_ReadsAsTheBareNumber()
    {
        Assert.Equal(320.ToString(CultureInfo.CurrentCulture), ImportFillText.Value(Fill(ImportFillField.Pages, 320)));
    }

    [Fact]
    public void ALoan_ReadsWithItsBorrowerAndDate_OrTheBorrowerAloneWithoutOne()
    {
        var day = new DateTime(2026, 10, 1);
        var text = ImportFillText.Value(Fill(ImportFillField.Loans, new[] { new ImportFillLoan("Anna", day), new ImportFillLoan("Bo", null) }));

        Assert.Equal(
            string.Format(Resources.ImportFill_Value_Loan, "Anna", day.ToString("d", CultureInfo.CurrentCulture)) + "; "
                + string.Format(Resources.ImportFill_Value_LoanUndated, "Bo"),
            text);
    }
}
