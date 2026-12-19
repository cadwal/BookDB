using System.IO;
using System.Linq;
using System.Xml.Linq;
using BookDB.TestSupport;
using Xunit;

namespace BookDB.Mobile.Tests.Localization;

/// <summary>
/// Wherever the phone says the computer cannot be reached, it also says where checking, browsing and sending
/// do work: on the home network, or through a VPN into it. Without that, a user in a shop on mobile data reads
/// the line as a fault. "VPN" is the same word in every shipped language, so it stands in for the sentence.
/// </summary>
public class HomeNetworkWordingTests
{
    private static readonly string[] UnreachableLines =
        ["Scan_Unreachable", "Browse_Offline", "Batch_OfflineReason", "Upload_Offline"];

    [Theory]
    [InlineData("")]
    [InlineData("de")]
    [InlineData("es")]
    [InlineData("fr")]
    [InlineData("it")]
    [InlineData("nl")]
    [InlineData("pt-BR")]
    [InlineData("pt-PT")]
    [InlineData("sv")]
    public void EveryUnreachableLineSaysWhereTheComputerCanBeReached(string locale)
    {
        var name = locale.Length == 0 ? "Resources.resx" : $"Resources.{locale}.resx";
        var values = XDocument.Load(Path.Combine(RepoRoot.Path, "src", "BookDB.Mobile", "Localization", name))
            .Root!.Elements("data")
            .ToDictionary(e => e.Attribute("name")!.Value, e => e.Element("value")?.Value ?? string.Empty);

        foreach (var key in UnreachableLines)
        {
            Assert.Contains("VPN", values[key]);
        }
    }
}
