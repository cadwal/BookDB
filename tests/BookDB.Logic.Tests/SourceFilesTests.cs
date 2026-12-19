using System;
using System.IO;
using System.Linq;
using BookDB.TestSupport;
using Xunit;

namespace BookDB.Logic.Tests;

/// <summary>
/// The walk every source-scanning guard reads through. If it ever descended into build output again, a stale
/// copy of a deleted file would keep those guards green, and nothing else in the suite would notice.
/// </summary>
public sealed class SourceFilesTests
{
    [Fact]
    public void Under_SkipsObjAndBinAtAnyDepth_AndMatchesThePattern()
    {
        var root = TestTemp.NewPath("");
        foreach (var relative in new[]
                 {
                     "Kept.cs",
                     "Feature/Kept.cs",
                     "Feature/Kept.axaml",
                     "obj/Stale.cs",
                     "bin/Debug/Stale.cs",
                     "Feature/obj/Release/Stale.cs",
                     "Feature/bin/Stale.cs",
                 })
        {
            var path = Path.Combine(root, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, string.Empty);
        }

        var found = SourceFiles.Under(root, "*.cs")
            .Select(path => Path.GetRelativePath(root, path).Replace('\\', '/'))
            .OrderBy(path => path, StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(new[] { "Feature/Kept.cs", "Kept.cs" }, found);
    }
}
