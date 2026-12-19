using System;
using System.Collections.Generic;

namespace BookDB.Models.Entities;

public class Book
{
    public int BookId { get; set; }

    public int? CollectionId { get; set; }

    public string Title { get; set; } = string.Empty;

    public string? Subtitle { get; set; }

    public int? PublisherId { get; set; }

    public string? PubPlace { get; set; }

    public string? PubDate { get; set; }

    public string? CopyrightDate { get; set; }

    public int? FormatId { get; set; }

    public int? EditionId { get; set; }

    public int? Pages { get; set; }

    public int Copies { get; set; } = 1;

    public string? Isbn { get; set; }

    public int? LanguageId { get; set; }

    public int? SeriesId { get; set; }

    public string? SeriesNumber { get; set; }

    public int ReadCount { get; set; }

    public int? RatingId { get; set; }

    public int? ConditionId { get; set; }

    public int? LocationId { get; set; }

    public int? OwnerId { get; set; }

    public int? StatusId { get; set; }

    public bool Signed { get; set; }

    public bool OutOfPrint { get; set; }

    public bool Favorite { get; set; }

    public string? Keywords { get; set; }

    public string? Comments { get; set; }

    public string? BookInfo { get; set; }

    public decimal? PurchasePrice { get; set; }

    // ISO 4217 alphabetic code (e.g. "SEK", "USD", "EUR") — never a symbol or locale-specific string.
    public string? PurchaseCurrency { get; set; }

    public int? PurchasePlaceId { get; set; }

    public decimal? ListPrice { get; set; }

    // ISO 4217 alphabetic code (e.g. "SEK", "USD", "EUR") — never a symbol or locale-specific string.
    public string? ListPriceCurrency { get; set; }

    public int? SourceId { get; set; }

    public string? ExternalId { get; set; }

    public string? MediaLink { get; set; }

    /// <summary>Alternative or original title (e.g. translated books).</summary>
    public string? AltTitle { get; set; }

    /// <summary>Amazon ASIN identifier from Readerware AM_ASIN field.</summary>
    public string? AmazonAsin { get; set; }

    /// <summary>Date the book was purchased. Distinct from Added/DATE_ENTERED.</summary>
    public DateTime? PurchaseDate { get; set; }

    /// <summary>Date the user last read this book.</summary>
    public DateTime? DateLastRead { get; set; }

    public bool Display { get; set; } = true;

    public int? ReadingLevelId { get; set; }

    public string? Issn { get; set; }
    public string? Lccn { get; set; }
    public string? DeweyDecimal { get; set; }
    public string? CallNumber { get; set; }

    public string? Dimensions { get; set; }
    public decimal? Weight { get; set; }

    // A WeightUnitCode ("oz", "lb", "g", "kg"), never a word; null for a weight with no unit given.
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

    /// <summary>As Readerware writes it, in Lexile's notation ("710L", "AD590L"); not parsed.</summary>
    public string? LexileLevel { get; set; }

    /// <summary>The raw barcode as Readerware scanned it; not necessarily an ISBN.</summary>
    public string? Barcode { get; set; }

    /// <summary>The user's own numbering, Readerware's USER_NUMBER.</summary>
    public string? UserNumber { get; set; }

    /// <summary>The condition of the dust jacket or cover, from the same list as <see cref="ConditionId"/>.</summary>
    public int? CoverConditionId { get; set; }

    public decimal? SalePrice { get; set; }

    // ISO 4217 alphabetic code (e.g. "SEK", "USD", "EUR") — never a symbol or locale-specific string.
    public string? SalePriceCurrency { get; set; }

    public DateTime? SaleDate { get; set; }

    public bool BuyerWaiting { get; set; }

    public DateTime Added { get; set; }

    public DateTime Updated { get; set; }

    public Collection? Collection { get; set; }

    public Publisher? Publisher { get; set; }

    public Format? Format { get; set; }

    public Edition? Edition { get; set; }

    public Language? Language { get; set; }

    public Series? Series { get; set; }

    public Rating? Rating { get; set; }

    public Condition? Condition { get; set; }

    public Condition? CoverCondition { get; set; }

    public Location? Location { get; set; }

    public Owner? Owner { get; set; }

    public Status? Status { get; set; }

    public PurchasePlace? PurchasePlace { get; set; }

    public Source? Source { get; set; }

    public ReadingLevel? ReadingLevel { get; set; }

    public ICollection<BookContributor> Contributors { get; set; } = [];

    public ICollection<BookCategory> Categories { get; set; } = [];

    public ICollection<BookImage> Images { get; set; } = [];

    /// <summary>A copy to change and save, so that this book stays as it was read: every column, and nothing it refers to.</summary>
    public Book CopyOfColumns()
    {
        var copy = (Book)MemberwiseClone();
        copy.Collection = null;
        copy.Publisher = null;
        copy.Format = null;
        copy.Edition = null;
        copy.Language = null;
        copy.Series = null;
        copy.Rating = null;
        copy.Condition = null;
        copy.CoverCondition = null;
        copy.Location = null;
        copy.Owner = null;
        copy.Status = null;
        copy.PurchasePlace = null;
        copy.Source = null;
        copy.ReadingLevel = null;
        copy.Contributors = [];
        copy.Categories = [];
        copy.Images = [];
        return copy;
    }
}
