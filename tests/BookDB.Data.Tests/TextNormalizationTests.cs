using Xunit;

namespace BookDB.Data.Tests;

public sealed class TextNormalizationTests
{
    private const string Composed = "Från";
    private const string Decomposed = "Från";

    [Fact]
    public void ToComposedForm_ComposesDecomposedText()
    {
        Assert.Equal(Composed, TextNormalization.ToComposedForm(Decomposed));
    }

    [Fact]
    public void ToComposedForm_ReturnsComposedTextAsItIs()
    {
        var text = "Fr" + "ån";

        Assert.Same(text, TextNormalization.ToComposedForm(text));
    }

    [Fact]
    public void ToComposedForm_KeepsNull()
    {
        Assert.Null(TextNormalization.ToComposedForm(null));
    }

    [Fact]
    public void ToComposedForm_KeepsTextThatCannotBeNormalized()
    {
        var loneSurrogate = "a\uD800b";

        Assert.Equal(loneSurrogate, TextNormalization.ToComposedForm(loneSurrogate));
    }

    [Fact]
    public void IgnoreCaseAndComposition_MatchesTheDecomposedAndUpperCaseForms()
    {
        var comparer = TextNormalization.IgnoreCaseAndComposition;

        Assert.True(comparer.Equals(Decomposed, "FRÅN"));
        Assert.Equal(comparer.GetHashCode(Decomposed), comparer.GetHashCode("FRÅN"));
        Assert.False(comparer.Equals(Decomposed, "Fran"));
    }
}
