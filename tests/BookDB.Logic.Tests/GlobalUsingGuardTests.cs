using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using BookDB.TestSupport;
using Xunit;

namespace BookDB.Logic.Tests;

/// <summary>
/// No global usings, in either of the two places one can be declared: a <c>global using</c> directive in a source
/// file, or a project file's <c>&lt;Using&gt;</c> item or enabled <c>ImplicitUsings</c>, which the SDK turns into
/// one. Every file names its own imports, so what a file depends on is read off its head, and moving it to another
/// project cannot silently lose a namespace it was given.
/// </summary>
public sealed class GlobalUsingGuardTests
{
    private static readonly string[] ScannedFolders = ["src", "tests"];

    private static readonly string[] ProjectFilePatterns = ["*.csproj", "*.props", "*.targets"];

    private static readonly Regex GlobalUsingDirective =
        new(@"^\s*global\s+using\b", RegexOptions.Multiline | RegexOptions.Compiled);

    private static readonly Regex ProjectGlobalUsing = new(
        @"<Using\b|<ImplicitUsings>\s*(?!disable\s*<)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    [Fact]
    public void NoSourceFile_DeclaresAGlobalUsing()
    {
        var offenders = ScannedFolders
            .SelectMany(folder => SourceFiles.Under(Path.Combine(RepoRoot.Path, folder), "*.cs"))
            .Where(file => GlobalUsingDirective.IsMatch(File.ReadAllText(file)))
            .Select(RelativeToRepository)
            .ToList();

        Assert.True(offenders.Count == 0,
            $"Import the namespace in each file that uses it instead: {string.Join(", ", offenders)}");
    }

    [Fact]
    public void NoProjectFile_DeclaresAGlobalUsing()
    {
        var projectFiles = ScannedFolders
            .SelectMany(folder => ProjectFilePatterns.SelectMany(pattern =>
                SourceFiles.Under(Path.Combine(RepoRoot.Path, folder), pattern)))
            .Concat(Directory.EnumerateFiles(RepoRoot.Path, "Directory.*"))
            .ToList();

        Assert.NotEmpty(projectFiles);

        var offenders = projectFiles
            .Where(file => ProjectGlobalUsing.IsMatch(File.ReadAllText(file)))
            .Select(RelativeToRepository)
            .ToList();

        Assert.True(offenders.Count == 0,
            $"A <Using> item, or ImplicitUsings set to anything but disable, makes a global using: {string.Join(", ", offenders)}");
    }

    private static string RelativeToRepository(string file)
        => Path.GetRelativePath(RepoRoot.Path, file).Replace('\\', '/');
}
