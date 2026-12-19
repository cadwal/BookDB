using BookDB.Companion.Host.Hosting;
using BookDB.Contracts;
using Xunit;

namespace BookDB.Companion.Host.Tests;

/// <summary>
/// The values both ends of the link must agree on. Each end once held its own, and the phone's deadline fell
/// below the desktop's lookup budget, so the slowest answer, "no source knew this ISBN", never reached it.
/// </summary>
public sealed class CompanionAgreementTests
{
    [Fact]
    public void ThePhonesPreviewDeadlineOutlastsTheDesktopsLookupBudget()
    {
        Assert.True(CompanionTimings.PreviewDeadline > CompanionTimings.PreviewLookupBudget);
        Assert.True(CompanionTimings.TransportAllowance > System.TimeSpan.Zero);
    }

    [Fact]
    public void TheHostAcceptsExactlyTheFrameSizeThePhoneIsHeldTo()
    {
        Assert.Equal(CompanionLimits.MaxMessageBytes, new CompanionHostOptions().MaxMessageBytes);
    }
}
