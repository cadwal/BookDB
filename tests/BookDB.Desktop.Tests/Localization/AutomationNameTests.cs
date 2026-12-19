using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using BookDB.TestSupport;
using Xunit;

namespace BookDB.Desktop.Tests.Localization;

/// <summary>
/// A screen reader announces an <c>AutomationProperties.Name</c> as written: a literal is English on every machine,
/// whatever the user's language. Every desktop view names its controls from a binding or an <c>x:Static</c> to a
/// resource, so the translated name is the one spoken. The scan reads the markup as text, comments aside.
/// </summary>
public class AutomationNameTests
{
    private static readonly Regex XmlComment = new("<!--.*?-->", RegexOptions.Singleline | RegexOptions.Compiled);
    private static readonly Regex AutomationName = new(
        @"AutomationProperties\.Name\s*=\s*""([^""]*)""", RegexOptions.Compiled);

    [Fact]
    public void EveryDesktopAutomationName_IsBindingOrResource()
    {
        var views = Path.Combine(RepoRoot.Path, "src", "BookDB.Desktop");
        var found = 0;
        var literals = new List<string>();

        foreach (var path in SourceFiles.Under(views, "*.axaml"))
        {
            var text = XmlComment.Replace(File.ReadAllText(path), string.Empty);
            foreach (Match match in AutomationName.Matches(text))
            {
                found++;
                var value = match.Groups[1].Value;
                if (!value.StartsWith('{'))
                    literals.Add($"{Path.GetRelativePath(RepoRoot.Path, path)}: \"{value}\"");
            }
        }

        Assert.True(found > 0, "No AutomationProperties.Name was found under src/BookDB.Desktop: the scan read nothing.");
        Assert.True(literals.Count == 0,
            "These AutomationProperties.Name values are literals; name them from a resource instead: "
            + string.Join("; ", literals));
    }
}
