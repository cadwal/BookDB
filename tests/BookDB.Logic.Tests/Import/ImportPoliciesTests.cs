using BookDB.Logic.Import;
using Xunit;

namespace BookDB.Logic.Tests.Import;

public class ImportPoliciesTests
{
    [Theory]
    [InlineData("AddNewOnly", ImportPolicy.AddNewOnly)]
    [InlineData("FillMissing", ImportPolicy.FillMissing)]
    [InlineData("Overwrite", ImportPolicy.Overwrite)]
    [InlineData("Skip", ImportPolicy.FillMissing)]
    [InlineData("Ask", ImportPolicy.FillMissing)]
    [InlineData(null, ImportPolicy.FillMissing)]
    [InlineData("", ImportPolicy.FillMissing)]
    public void ASavedChoice_IsRead_AndOneSavedBefore42ReadsAsFillingIn(string? saved, ImportPolicy expected) =>
        Assert.Equal(expected, ImportPolicies.Parse(saved));

    [Theory]
    [InlineData(ImportPolicy.AddNewOnly)]
    [InlineData(ImportPolicy.FillMissing)]
    [InlineData(ImportPolicy.Overwrite)]
    public void EveryChoice_ReadsBackAsItWasSaved(ImportPolicy policy) =>
        Assert.Equal(policy, ImportPolicies.Parse(ImportPolicies.ToSetting(policy)));
}
