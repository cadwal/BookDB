using BookDB.Models.Enums;

namespace BookDB.Desktop.Books;

public sealed record SearchFieldOption(SearchField Field, string Label)
{
    public override string ToString() => Label;
}
