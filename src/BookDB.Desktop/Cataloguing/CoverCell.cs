namespace BookDB.Desktop.Cataloguing;

/// <summary>
/// Represents one column slot in the cover row — either a real CoverOption or an empty placeholder.
/// Aligned to AllColumnNames so the cover UniformGrid stays in sync with field data columns.
/// </summary>
public sealed class CoverCell
{
    public string ColumnName { get; init; } = string.Empty;
    public CoverOption? Cover { get; init; }
    public bool HasCover => Cover is not null;
}
