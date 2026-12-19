using System;
using System.Collections.Generic;
using System.Globalization;
using BookDB.Models.Enums;

namespace BookDB.Logic.Import;

/// <summary>
/// Reads Readerware's <c>WEIGHT</c>, which is text: a number in the invariant culture, then optionally a unit word
/// ("7.8 ounces", "2.8 pounds", "350 g"). The number is kept as Readerware had it, never converted.
/// </summary>
public static class ReaderwareWeight
{
    private static readonly Dictionary<string, WeightUnit> UnitWords = new(StringComparer.OrdinalIgnoreCase)
    {
        ["ounces"] = WeightUnit.Ounce, ["ounce"] = WeightUnit.Ounce, ["oz"] = WeightUnit.Ounce, ["oz."] = WeightUnit.Ounce,
        ["pounds"] = WeightUnit.Pound, ["pound"] = WeightUnit.Pound, ["lb"] = WeightUnit.Pound, ["lbs"] = WeightUnit.Pound,
        ["lb."] = WeightUnit.Pound, ["lbs."] = WeightUnit.Pound,
        ["grams"] = WeightUnit.Gram, ["gram"] = WeightUnit.Gram, ["g"] = WeightUnit.Gram,
        ["kilograms"] = WeightUnit.Kilogram, ["kilogram"] = WeightUnit.Kilogram, ["kg"] = WeightUnit.Kilogram,
    };

    /// <summary>
    /// The weight and its unit code. Empty text, a number that does not read, and a unit word not known give no
    /// weight at all; a bare number gives a weight with no unit.
    /// </summary>
    public static (decimal? Weight, string? Unit) Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return (null, null);

        var trimmed = text.Trim();
        var numberEnd = 0;
        while (numberEnd < trimmed.Length && (char.IsAsciiDigit(trimmed[numberEnd]) || trimmed[numberEnd] == '.'))
            numberEnd++;

        if (!decimal.TryParse(trimmed.AsSpan(0, numberEnd), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var weight))
            return (null, null);

        var unitWord = trimmed[numberEnd..].Trim();
        if (unitWord.Length == 0) return (weight, null);
        return UnitWords.TryGetValue(unitWord, out var unit) ? (weight, WeightUnitCode.For(unit)) : (null, null);
    }
}
