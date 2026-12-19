using System.Globalization;

namespace BookDB.Logic.Lookups;

/// <summary>The setting that names the collection a new book goes into: a collection id, invariant.</summary>
public static class DefaultCollectionSetting
{
    public const string Key = "DefaultCollectionId";

    public static string? Format(int? collectionId) => collectionId?.ToString(CultureInfo.InvariantCulture);

    public static int? Parse(string? value)
        => int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var collectionId) ? collectionId : null;
}
