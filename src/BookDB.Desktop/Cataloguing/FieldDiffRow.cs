using System.Collections.Generic;

namespace BookDB.Desktop.Cataloguing;

/// <summary>
/// Wraps a FieldDiff with observable SourceValueOption collection for UI binding.
/// SourceValues is always aligned to AllColumnNames — each column has exactly one entry
/// (with null Value when that source has no data for this field).
/// </summary>
public sealed class FieldDiffRow
{
    /// <summary>Raw internal key from the Logic layer (e.g. "PubDate"). Used for data lookups in BuildMergedMetadata.</summary>
    public string RawKey { get; init; } = string.Empty;
    /// <summary>Localized display name shown in the UI (e.g. "Utgivningsdatum" in Swedish).</summary>
    public string FieldName { get; init; } = string.Empty;
    public string? CurrentValue { get; init; }
    public List<SourceValueOption> SourceValues { get; init; } = [];
}
