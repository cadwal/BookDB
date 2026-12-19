using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using BookDB.Desktop.Books;
using BookDB.Desktop.Localization;
using BookDB.Logic.Import;
using BookDB.Models.Enums;

namespace BookDB.Desktop.Import;

/// <summary>One line of the fills list: the book, the field and the backup's value, worded.</summary>
public sealed record ImportFillRow(string Book, string Field, string Value);

/// <summary>
/// Words an <see cref="ImportFill"/> from the resources, in the current culture: the field by the label the editor
/// shows it under, and the value as the editor would. <c>ImportFillTextTests</c> proves every field is mapped.
/// </summary>
public static class ImportFillText
{
    public static ImportFillRow Describe(ImportFill fill) => new(fill.Book, FieldName(fill.Field), Value(fill));

    public static string FieldName(ImportFillField field) => field switch
    {
        ImportFillField.Collection             => Resources.Print_Column_Collection,
        ImportFillField.Subtitle               => Resources.BookEditForm_Label_Subtitle,
        ImportFillField.AltTitle               => Resources.BookEditForm_Label_AltTitle,
        ImportFillField.Isbn                   => Resources.BookEditForm_Label_Isbn,
        ImportFillField.Contributors           => Resources.ManageLookups_Tab_Person,
        ImportFillField.Publisher              => Resources.BookEditForm_Label_Publisher,
        ImportFillField.PubPlace               => Resources.BookEditForm_Label_PubPlace,
        ImportFillField.PubDate                => Resources.BookEditForm_Label_Year,
        ImportFillField.CopyrightDate          => Resources.BookEditForm_Label_CopyrightDate,
        ImportFillField.Format                 => Resources.BookEditForm_Label_Format,
        ImportFillField.Edition                => Resources.BookEditForm_Label_Edition,
        ImportFillField.Pages                  => Resources.BookEditForm_Label_Pages,
        ImportFillField.Language               => Resources.BookEditForm_Label_Language,
        ImportFillField.Series                 => Resources.BookEditForm_Label_Series,
        ImportFillField.SeriesNumber           => Resources.BookEditForm_Label_SeriesNumber,
        ImportFillField.Categories             => Resources.BookEditForm_Label_Category,
        ImportFillField.Rating                 => Resources.BookEditForm_Label_Rating,
        ImportFillField.Condition              => Resources.BookEditForm_Label_Condition,
        ImportFillField.CoverCondition         => Resources.BookEditForm_Label_CoverCondition,
        ImportFillField.Location               => Resources.BookEditForm_Label_Location,
        ImportFillField.Owner                  => Resources.BookEditForm_Label_Owner,
        ImportFillField.Status                 => Resources.BookEditForm_Label_Status,
        ImportFillField.ReadingLevel           => Resources.BookEditForm_Label_ReadingLevel,
        ImportFillField.Keywords               => Resources.BookEditForm_Label_Keywords,
        ImportFillField.Comments               => Resources.BookEditForm_Label_Comments,
        ImportFillField.BookInfo               => Resources.BookEditForm_Label_BookInfo,
        ImportFillField.Signed                 => Resources.BookEditForm_Flag_Signed,
        ImportFillField.PurchasePrice          => Resources.BookEditForm_Label_PurchasePrice,
        ImportFillField.PurchasePlace          => Resources.BookEditForm_Label_PurchasePlace,
        ImportFillField.PurchaseDate           => Resources.BookEditForm_Label_PurchaseDate,
        ImportFillField.ListPrice              => Resources.BookEditForm_Label_ListPrice,
        ImportFillField.Source                 => Resources.BookEditForm_Label_Source,
        ImportFillField.ExternalId             => Resources.BookEditForm_Label_ExtId,
        ImportFillField.MediaLink              => Resources.BookEditForm_Label_MediaLink,
        ImportFillField.AmazonAsin             => Resources.ImportFill_Field_AmazonAsin,
        ImportFillField.DateLastRead           => Resources.ImportFill_Field_DateLastRead,
        ImportFillField.Barcode                => Resources.BookEditForm_Label_Barcode,
        ImportFillField.UserNumber             => Resources.BookEditForm_Label_UserNumber,
        ImportFillField.SalePrice              => Resources.BookEditForm_Label_SalePrice,
        ImportFillField.SaleDate               => Resources.BookEditForm_Label_SaleDate,
        ImportFillField.BuyerWaiting           => Resources.BookEditForm_Flag_BuyerWaiting,
        ImportFillField.Issn                   => Resources.Label_ISSN,
        ImportFillField.Lccn                   => Resources.Label_LCCN,
        ImportFillField.DeweyDecimal           => Resources.Label_DeweyDecimal,
        ImportFillField.CallNumber             => Resources.Label_CallNumber,
        ImportFillField.Dimensions             => Resources.Label_Dimensions,
        ImportFillField.Weight                 => Resources.Label_Weight,
        ImportFillField.ItemValue              => Resources.Label_ItemValue,
        ImportFillField.ValuationDate          => Resources.Label_ValuationDate,
        ImportFillField.AmazonNewValue         => Resources.Label_AmazonNew,
        ImportFillField.AmazonUsedValue        => Resources.Label_AmazonUsed,
        ImportFillField.AmazonCollectibleValue => Resources.Label_AmazonCollectible,
        ImportFillField.AmazonNewCount         => string.Format(Resources.ImportFill_Field_Count, Resources.Label_AmazonNew),
        ImportFillField.AmazonUsedCount        => string.Format(Resources.ImportFill_Field_Count, Resources.Label_AmazonUsed),
        ImportFillField.AmazonCollectibleCount => string.Format(Resources.ImportFill_Field_Count, Resources.Label_AmazonCollectible),
        ImportFillField.SalesRank              => Resources.Label_SalesRank,
        ImportFillField.LexileLevel            => Resources.Label_LexileLevel,
        ImportFillField.CoverImages            => Resources.BookImageType_Cover,
        ImportFillField.Thumbnails             => Resources.BookImageType_Thumbnail,
        ImportFillField.Volumes                => Resources.ImportFill_Field_Volumes,
        ImportFillField.Loans                  => Resources.ImportFill_Field_Loans,
        _ => throw new ArgumentOutOfRangeException(nameof(field), field, "Unmapped ImportFillField"),
    };

    public static string Value(ImportFill fill) => fill.Value switch
    {
        string text => text,
        DateTime date => date.ToString("d", CultureInfo.CurrentCulture),
        decimal number => number.ToString(CultureInfo.CurrentCulture),
        int count when fill.Field is ImportFillField.CoverImages or ImportFillField.Thumbnails =>
            string.Format(CultureInfo.CurrentCulture,
                CountedText.Pick(count, Resources.ImportFill_Value_Images_One, Resources.ImportFill_Value_Images_Other), count),
        int number => number.ToString(CultureInfo.CurrentCulture),
        bool => Resources.ImportFill_Value_Yes,
        // The unit's symbol, not the unit box's label, which is plural whatever the number.
        ImportFillQuantity { Unit: { } code } quantity when fill.Field == ImportFillField.Weight && WeightUnitCode.TryParse(code, out var unit) =>
            $"{quantity.Amount.ToString(CultureInfo.CurrentCulture)} {WeightUnitOption.Symbol(unit.Value)}",
        ImportFillQuantity quantity when fill.Field is ImportFillField.PurchasePrice or ImportFillField.ListPrice or ImportFillField.SalePrice =>
            $"{PriceDisplay.WithDecimalsOf(quantity.Amount, quantity.Unit)!.Value.ToString(CultureInfo.CurrentCulture)} {quantity.Unit}".TrimEnd(),
        ImportFillQuantity quantity => $"{quantity.Amount.ToString(CultureInfo.CurrentCulture)} {quantity.Unit}".TrimEnd(),
        ImportFillContents contents => string.Format(CultureInfo.CurrentCulture, Resources.ImportFill_Value_Contents, contents.Volumes, contents.Chapters),
        IEnumerable<ImportFillLoan> loans => string.Join("; ", loans.Select(Loan)),
        IEnumerable<string> names => string.Join("; ", names),
        _ => Convert.ToString(fill.Value, CultureInfo.CurrentCulture) ?? string.Empty,
    };

    private static string Loan(ImportFillLoan loan) => loan.Loaned is { } loaned
        ? string.Format(Resources.ImportFill_Value_Loan, loan.Borrower, loaned.ToString("d", CultureInfo.CurrentCulture))
        : string.Format(Resources.ImportFill_Value_LoanUndated, loan.Borrower);
}
