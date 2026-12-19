using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

namespace BookDB.Models.Enums;

/// <summary>
/// The culture-invariant code each <see cref="WeightUnit"/> is stored as. A stored code outlives a rename of the
/// enum's members, so the two are mapped here rather than by name.
/// </summary>
public static class WeightUnitCode
{
    private static readonly Dictionary<WeightUnit, string> Codes = new()
    {
        [WeightUnit.Ounce] = "oz",
        [WeightUnit.Pound] = "lb",
        [WeightUnit.Gram] = "g",
        [WeightUnit.Kilogram] = "kg",
    };

    public static string For(WeightUnit unit) => Codes[unit];

    public static bool TryParse(string? code, [NotNullWhen(true)] out WeightUnit? unit)
    {
        foreach (var (candidate, candidateCode) in Codes)
        {
            if (string.Equals(code, candidateCode, StringComparison.Ordinal))
            {
                unit = candidate;
                return true;
            }
        }
        unit = null;
        return false;
    }
}
