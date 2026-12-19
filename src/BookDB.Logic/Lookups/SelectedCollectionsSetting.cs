using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using BookDB.Models;

namespace BookDB.Logic.Lookups;

/// <summary>The setting that names the collections shown: their ids and the Uncategorized entry's, invariant.</summary>
public static class SelectedCollectionsSetting
{
    public const string Key = "LastSelectedCollectionIds";

    public static string Format(IEnumerable<int> collectionIds)
        => string.Join(',', collectionIds.Select(id => id.ToString(CultureInfo.InvariantCulture)));

    /// <summary>The ids stored, without anything that is neither a collection's id nor the Uncategorized entry's.</summary>
    public static HashSet<int> Parse(string value)
        // Up to 4.0.1 the ids were written in the display culture, and Swedish writes -1 with U+2212.
        => value.Replace('\u2212', '-')
            .Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(id => int.TryParse(id, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) ? parsed : 0)
            .Where(id => id is > 0 or CollectionFilter.Uncategorized)
            .ToHashSet();
}
