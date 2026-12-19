using System;
using System.Collections.Generic;

namespace BookDB.Logic.Import;

/// <summary>A single parsed record from the READERWARE file, before DB resolution.</summary>
public class ParsedBook
{
    public int RowKey { get; set; }
    public string Title { get; set; } = string.Empty;
    public string? Subtitle { get; set; }
    public string? AltTitle { get; set; }
    public string? Isbn { get; set; }
    public string? AmazonAsin { get; set; }
    public string? PubPlace { get; set; }
    public string? PubDate { get; set; }
    public string? CopyrightDate { get; set; }
    public int? Pages { get; set; }
    public int Copies { get; set; } = 1;
    public string? SeriesNumber { get; set; }
    /// <summary>True when <c>SIGNED</c>, a key into <c>SIGNED_LIST</c>, is above 0.</summary>
    public bool Signed { get; set; }
    public string? Barcode { get; set; }
    public string? UserNumber { get; set; }
    public decimal? SalePrice { get; set; }
    /// <summary>The currency code the import gives the sale price: <see cref="ImportCurrencies.Apply"/> sets it.</summary>
    public string? SalePriceCurrency { get; set; }
    public DateTime? SaleDate { get; set; }
    public bool BuyerWaiting { get; set; }
    public DateTime? DateLastUpdated { get; set; }
    public bool OutOfPrint { get; set; }
    public bool Favorite { get; set; }
    public string? Keywords { get; set; }
    public string? Comments { get; set; }
    public string? BookInfo { get; set; }
    public string? ExternalId { get; set; }
    public string? MediaLink { get; set; }
    public decimal? PurchasePrice { get; set; }
    public decimal? ListPrice { get; set; }
    /// <summary>
    /// Readerware's <c>CURRENCY_SYMBOL</c> as written (<c>$</c>, <c>kr</c>, <c>SEK</c>), one for all of the book's prices;
    /// the three currency codes are set from it by <see cref="ImportCurrencies.Apply"/>, never by the parser.
    /// </summary>
    public string? CurrencySymbol { get; set; }
    public string? PurchaseCurrency { get; set; }
    public string? ListPriceCurrency { get; set; }
    public DateTime? PurchaseDate { get; set; }
    public int ReadCount { get; set; }
    public DateTime? DateEntered { get; set; }
    public DateTime? DateLastRead { get; set; }

    public string? Issn { get; set; }
    public string? Lccn { get; set; }
    public string? DeweyDecimal { get; set; }
    public string? CallNumber { get; set; }

    public string? Dimensions { get; set; }
    public decimal? Weight { get; set; }
    public string? WeightUnit { get; set; }

    public decimal? ItemValue { get; set; }
    public DateTime? ValuationDate { get; set; }

    public decimal? AmazonNewValue { get; set; }
    public decimal? AmazonUsedValue { get; set; }
    public decimal? AmazonCollectibleValue { get; set; }
    public int? AmazonNewCount { get; set; }
    public int? AmazonUsedCount { get; set; }
    public int? AmazonCollectibleCount { get; set; }
    public int? SalesRank { get; set; }

    public string? LexileLevel { get; set; }


    // Resolved name strings (populated at parse time from backup list files)
    public string? PublisherName { get; set; }
    public string? SeriesName { get; set; }
    public string? FormatName { get; set; }
    public string? EditionName { get; set; }
    public string? LanguageName { get; set; }
    public string? RatingName { get; set; }
    public string? ConditionName { get; set; }
    public string? CoverConditionName { get; set; }
    public string? LocationName { get; set; }
    public string? OwnerName { get; set; }
    public string? StatusName { get; set; }
    public string? SourceName { get; set; }
    public string? PurchasePlaceName { get; set; }
    public string? ReadingLevelName { get; set; }

    /// <summary>Resolved contributor names with roles. Populated at parse time from CONTRIBUTOR file.</summary>
    public List<(string Role, string DisplayName, string SortName)> ResolvedContributors { get; set; } = [];

    /// <summary>Resolved category names from CATEGORY_LIST. Populated at parse time.</summary>
    public List<string> ResolvedCategoryNames { get; set; } = [];
}
