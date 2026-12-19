using System;
using System.IO;

namespace BookDB.TestSupport;

/// <summary>
/// Where the repository is, for the tests that read the source tree itself rather than the build output —
/// the resx sync and shared-vocabulary guards, the source scans, the winget manifest check.
/// <para>
/// Walking up from the test binary only works while the binary sits inside the repository. An out-of-tree
/// build — <c>-p:ArtifactsPath=…</c>, the only way to build on Linux against a tree Windows also builds —
/// puts it somewhere else, and every one of those tests fails at once. <c>BOOKDB_REPO_ROOT</c> is the answer
/// for that case; the walk stays as the everyday default, so nothing has to be set to run the suite normally.
/// </para>
/// <para>
/// A linked source file rather than a project: it compiles into each test assembly that needs it, which adds
/// no assembly for coverage to measure and no reference between test projects.
/// </para>
/// </summary>
internal static class RepoRoot
{
    private const string Marker = "BookDB.slnx";
    private const string OverrideVariable = "BOOKDB_REPO_ROOT";

    private static readonly Lazy<string> Located = new(Locate);

    /// <summary>Absolute path of the repository root. Throws rather than returning null: a test that cannot
    /// find the tree it is supposed to read has nothing left to assert, and skipping would hide that.</summary>
    internal static string Path => Located.Value;

    private static string Locate()
    {
        var overridden = Environment.GetEnvironmentVariable(OverrideVariable);
        if (!string.IsNullOrWhiteSpace(overridden))
        {
            var full = System.IO.Path.GetFullPath(overridden);
            if (!File.Exists(System.IO.Path.Combine(full, Marker)))
            {
                throw new InvalidOperationException(
                    $"{OverrideVariable} is set to '{overridden}', which holds no {Marker}.");
            }

            return full;
        }

        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(System.IO.Path.Combine(dir.FullName, Marker)))
                return dir.FullName;

            dir = dir.Parent;
        }

        throw new InvalidOperationException(
            $"No {Marker} above '{AppContext.BaseDirectory}'. This is what an out-of-tree build looks like — " +
            $"set {OverrideVariable} to the repository root.");
    }
}
