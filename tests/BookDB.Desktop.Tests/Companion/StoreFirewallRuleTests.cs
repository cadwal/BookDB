using System.IO;
using System.Linq;
using System.Xml.Linq;
using BookDB.Desktop.Companion;
using BookDB.TestSupport;
using Xunit;

namespace BookDB.Desktop.Tests.Companion;

/// <summary>
/// The Store package's firewall rule and the Settings line that names it must agree on the port: a manifest
/// is fixed when the package is built, and a drift would send a Store user's phone to a port nothing opened
/// while Settings said all was well.
/// </summary>
public sealed class StoreFirewallRuleTests
{
    private static readonly XNamespace Desktop2 = "http://schemas.microsoft.com/appx/manifest/desktop/windows10/2";

    [Fact]
    public void TheManifestOpensThePortSettingsNames_ForTcpAndUdp()
    {
        var template = Path.Combine(RepoRoot.Path, "packaging", "msix", "AppxManifest.xml.template");
        var rules = XDocument.Load(template).Descendants(Desktop2 + "Rule").ToList();

        Assert.Equal(["TCP", "UDP"], rules.Select(rule => (string)rule.Attribute("IPProtocol")!).Order());
        foreach (var rule in rules)
        {
            Assert.Equal("in", (string)rule.Attribute("Direction")!);
            Assert.Equal(CompanionHostManager.PackagedPort, (int)rule.Attribute("LocalPortMin")!);
            Assert.Equal(CompanionHostManager.PackagedPort, (int)rule.Attribute("LocalPortMax")!);
        }
    }
}
