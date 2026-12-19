using System.Collections.Generic;
using System.Linq;
using BookDB.Models.Entities;

namespace BookDB.Logic.Library;

/// <summary>
/// A book has one primary image, which the schema enforces. Where rows from before that rule carry several, the one
/// kept is the front cover with the lowest <see cref="BookImage.DisplayOrder"/>, then the lowest id: the order each
/// engine's migration script uses, so a restored archive comes out as an upgraded library would.
/// </summary>
public static class PrimaryImageRule
{
    public static IReadOnlySet<int> ExtraPrimaryImageIds(IEnumerable<BookImage> images) =>
        images.Where(image => image.IsPrimary)
            .GroupBy(image => image.BookId)
            .SelectMany(book => book
                .OrderBy(image => image.BookImageTypeId == BookImageTypeId.FrontCover ? 0 : 1)
                .ThenBy(image => image.DisplayOrder)
                .ThenBy(image => image.BookImageId)
                .Skip(1))
            .Select(image => image.BookImageId)
            .ToHashSet();

    public static void DemoteExtraPrimaries(IEnumerable<BookImage> images, IReadOnlySet<int> extraPrimaryImageIds)
    {
        foreach (var image in images)
            if (extraPrimaryImageIds.Contains(image.BookImageId))
                image.IsPrimary = false;
    }
}
