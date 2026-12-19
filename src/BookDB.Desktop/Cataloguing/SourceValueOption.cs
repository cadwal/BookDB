using CommunityToolkit.Mvvm.ComponentModel;

namespace BookDB.Desktop.Cataloguing;

/// <summary>
/// A selectable source value within a FieldDiffRow.
/// </summary>
public sealed class SourceValueOption : ObservableObject
{
    public string SourceName { get; init; } = string.Empty;
    public string? Value { get; init; }

    public bool IsSelected
    {
        get;
        set => SetProperty(ref field, value);
    }
}
