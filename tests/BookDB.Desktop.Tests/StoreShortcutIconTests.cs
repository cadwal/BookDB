using System.Linq;
using System.IO;
using System.Xml.Linq;
using BookDB.TestSupport;
using Xunit;

namespace BookDB.Desktop.Tests;

/// <summary>
/// Given a bare package-relative <c>Icon</c>, Windows stores the Store shortcut's icon as a package resource
/// string (<c>@{…?ms-resource://…}</c>), which the shell on Windows 11 26H2 draws as a blank page; given
/// <c>[{Package}]\…</c>, it stores the installed file's path, which it draws.
/// </summary>
public sealed class StoreShortcutIconTests
{
    private static readonly XNamespace Desktop7 = "http://schemas.microsoft.com/appx/manifest/desktop/windows10/7";

    [Fact]
    public void TheShortcutNamesItsIconThroughThePackageFolder()
    {
        var template = Path.Combine(RepoRoot.Path, "packaging", "msix", "AppxManifest.xml.template");
        var shortcut = XDocument.Load(template).Descendants(Desktop7 + "Shortcut").Single();

        Assert.Equal(@"[{Package}]\BookDB.Desktop.exe", (string)shortcut.Attribute("Icon")!);
    }
}
