using System.Collections.Generic;

namespace BookDB.Models.Results;

/// <summary>Result of the maintenance pass that rewrites the library's text in composed form (NFC).</summary>
public sealed record TextNormalizationResult(bool Success, string? SafetyBackupPath, string? ErrorMessage)
{
    /// <summary>How many rows had a value rewritten, per table and column. Empty when every value was already
    /// composed.</summary>
    public IReadOnlyList<NormalizedColumn> Columns { get; init; } = [];

    /// <summary>Lookup rows whose name became another row's once composed, merged into that row.</summary>
    public IReadOnlyList<NormalizationCollision> Merged { get; init; } = [];

    /// <summary>Rows whose unique name became another row's once composed, in a table with no merge: left as they
    /// were, for the user to rename or remove.</summary>
    public IReadOnlyList<NormalizationCollision> LeftAsIs { get; init; } = [];

    public bool ChangedAnything => Columns.Count > 0 || Merged.Count > 0;
}

public sealed record NormalizedColumn(string Table, string Column, int Rows);

/// <summary>A row of <paramref name="Table"/> named <paramref name="Name"/> that matches another row once composed.</summary>
public sealed record NormalizationCollision(string Table, string Name);
