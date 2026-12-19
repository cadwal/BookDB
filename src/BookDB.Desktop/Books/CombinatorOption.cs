
namespace BookDB.Desktop.Books;

public sealed record CombinatorOption(string Key, string Label)
{
    public override string ToString() => Label;
}
