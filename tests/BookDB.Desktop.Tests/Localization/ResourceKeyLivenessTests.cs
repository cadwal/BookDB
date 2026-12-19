using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using BookDB.TestSupport;
using Xunit;

namespace BookDB.Desktop.Tests.Localization;

/// <summary>
/// A resource key nothing names is dead weight in nine locale files. Every key in the neutral resx must appear as
/// a whole word in some <c>.cs</c>, <c>.axaml</c> or <c>.sql</c> file under <c>src</c>: the lookup-table keys are
/// named only by the <c>ResourceKey</c> column of the SQL seeds, which live in the data provider projects. The
/// generated <c>Resources.Designer.cs</c> names every key by construction and is not searched, or the test would
/// pass whatever the tree holds.
/// </summary>
public class ResourceKeyLivenessTests
{
    /// <summary>Keys built by string concatenation, so no source names them whole; each is pinned by its own test.</summary>
    private static readonly string[] DynamicPrefixes = ["Print_Column_"];

    private static readonly Regex Word = new(@"\w+", RegexOptions.Compiled);
    private static readonly Regex CommentLine = new(@"^\s*//.*$", RegexOptions.Multiline | RegexOptions.Compiled);

    [Fact]
    public void EveryNeutralKey_IsNamedBySomeSource()
    {
        var neutral = Path.Combine(RepoRoot.Path, "src", "BookDB.Desktop", "Localization", "Resources.resx");
        Assert.True(File.Exists(neutral), $"resx not found at: {neutral}");
        var keys = XDocument.Load(neutral).Root!.Elements("data")
            .Select(data => (string)data.Attribute("name")!)
            .Distinct();

        var words = ReadSourceWords();
        var unreferenced = keys
            .Where(key => !DynamicPrefixes.Any(prefix => key.StartsWith(prefix, StringComparison.Ordinal)))
            .Where(key => !words.Contains(key))
            .OrderBy(key => key, StringComparer.Ordinal)
            .ToList();

        Assert.True(unreferenced.Count == 0,
            "These resource keys are named by no .cs, .axaml or .sql under src: " + string.Join(", ", unreferenced));
    }

    private static HashSet<string> ReadSourceWords()
    {
        var words = new HashSet<string>(StringComparer.Ordinal);
        var paths = SourceFiles.Under(Path.Combine(RepoRoot.Path, "src"))
            .Where(path => path.EndsWith(".cs", StringComparison.Ordinal)
                || path.EndsWith(".axaml", StringComparison.Ordinal)
                || path.EndsWith(".sql", StringComparison.Ordinal))
            .Where(path => !path.EndsWith("Resources.Designer.cs", StringComparison.Ordinal));

        foreach (var path in paths)
        {
            var text = path.EndsWith(".cs", StringComparison.Ordinal)
                ? CommentLine.Replace(File.ReadAllText(path), string.Empty)
                : File.ReadAllText(path);
            foreach (Match match in Word.Matches(text))
                words.Add(match.Value);
        }

        return words;
    }
}
