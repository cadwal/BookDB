using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Enumeration;

namespace BookDB.TestSupport;

/// <summary>
/// The source files under a directory of the repository, for the guards that scan the tree as text.
/// <para>
/// <c>obj/</c> and <c>bin/</c> are pruned from the walk, not filtered after it, at any depth. What the build
/// writes there is not source: a stale copy of a deleted file keeps a guard green that should fail, generated
/// code can trip one that should pass, and the Android head's <c>obj/Release</c> is large enough that reading
/// it ran a Linux test host out of memory.
/// </para>
/// </summary>
internal static class SourceFiles
{
    /// <summary>Full paths of the files under <paramref name="directory"/> whose names match
    /// <paramref name="searchPattern"/> (<c>*</c> and <c>?</c>, as <see cref="Directory.EnumerateFiles(string, string)"/>
    /// takes), skipping every <c>obj</c> and <c>bin</c> folder beneath it.</summary>
    internal static IEnumerable<string> Under(string directory, string searchPattern = "*")
    {
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            AttributesToSkip = 0,
            IgnoreInaccessible = false,
        };

        return new FileSystemEnumerable<string>(
            directory,
            (ref FileSystemEntry entry) => entry.ToFullPath(),
            options)
        {
            ShouldIncludePredicate = (ref FileSystemEntry entry) =>
                !entry.IsDirectory && FileSystemName.MatchesSimpleExpression(searchPattern, entry.FileName),
            ShouldRecursePredicate = (ref FileSystemEntry entry) => !IsBuildOutput(entry.FileName),
        };
    }

    private static bool IsBuildOutput(ReadOnlySpan<char> folderName)
        => folderName.Equals("obj", StringComparison.OrdinalIgnoreCase)
            || folderName.Equals("bin", StringComparison.OrdinalIgnoreCase);
}
