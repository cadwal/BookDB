using BookDB.Desktop.UpdateCheck;
using Xunit;

namespace BookDB.Desktop.Tests.UpdateCheck;

public class UpdateVersionTests
{
    [Theory]
    [InlineData("3.2.0", 3, 2, 0)]
    [InlineData("v3.2.0", 3, 2, 0)]
    [InlineData("V3.2.1", 3, 2, 1)]
    [InlineData("3.2", 3, 2, 0)]
    [InlineData("3.1.0.5", 3, 1, 0)]
    public void TryParse_AcceptsStableVersions(string text, int major, int minor, int patch)
    {
        Assert.True(UpdateVersion.TryParse(text, out var v));
        Assert.Equal(new UpdateVersion(major, minor, patch), v);
    }

    [Theory]
    [InlineData("3.2.0-beta")]   // pre-release ignored
    [InlineData("3.2.0+build")]  // build metadata ignored
    [InlineData("not-a-version")]
    [InlineData("17")]           // a bare number is a count or a year as likely as a version
    [InlineData("")]
    [InlineData(null)]
    public void TryParse_RejectsPrereleaseAndGarbage(string? text)
    {
        Assert.False(UpdateVersion.TryParse(text, out _));
    }

    [Fact]
    public void Compare_OrdersByMajorMinorPatch()
    {
        Assert.True(V("3.2.0") > V("3.1.9"));
        Assert.True(V("3.2.1") > V("3.2.0"));
        Assert.True(V("4.0.0") > V("3.9.9"));
        Assert.False(V("3.1.0") > V("3.1.0"));
        Assert.True(V("3.1.0") <= V("3.1.0"));
    }

    private static UpdateVersion V(string s) { UpdateVersion.TryParse(s, out var v); return v; }
}
