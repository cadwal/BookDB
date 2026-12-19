using BookDB.Models.Enums;

namespace BookDB.Desktop.Books;

public sealed record SearchOperatorOption(SearchOperator Operator, string Label)
{
    public override string ToString() => Label;
}
