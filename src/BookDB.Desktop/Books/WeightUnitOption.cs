using System;
using System.Collections.Generic;
using System.Linq;
using BookDB.Desktop.Localization;
using BookDB.Models.Enums;

namespace BookDB.Desktop.Books;

/// <summary>A choice in the weight's unit box: a stored <see cref="WeightUnitCode"/>, or none.</summary>
public sealed record WeightUnitOption(string? Code, string Label)
{
    public override string ToString() => Label;

    public static IReadOnlyList<WeightUnitOption> Create() =>
        [new(null, string.Empty), .. Enum.GetValues<WeightUnit>().Select(unit => new WeightUnitOption(WeightUnitCode.For(unit), Describe(unit)))];

    public static string Describe(WeightUnit unit) => unit switch
    {
        WeightUnit.Ounce    => Resources.WeightUnit_Ounce,
        WeightUnit.Pound    => Resources.WeightUnit_Pound,
        WeightUnit.Gram     => Resources.WeightUnit_Gram,
        WeightUnit.Kilogram => Resources.WeightUnit_Kilogram,
        _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, null),
    };

    /// <summary>The unit's symbol, which takes no plural, for a weight written with its number.</summary>
    public static string Symbol(WeightUnit unit) => unit switch
    {
        WeightUnit.Ounce    => Resources.WeightUnit_Ounce_Symbol,
        WeightUnit.Pound    => Resources.WeightUnit_Pound_Symbol,
        WeightUnit.Gram     => Resources.WeightUnit_Gram_Symbol,
        WeightUnit.Kilogram => Resources.WeightUnit_Kilogram_Symbol,
        _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, null),
    };
}
