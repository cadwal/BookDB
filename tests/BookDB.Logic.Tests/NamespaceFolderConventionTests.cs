using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using BookDB.TestSupport;
using Xunit;

namespace BookDB.Logic.Tests;

/// <summary>
/// The convention the project layout rests on: a file's namespace is its folder path. It is what lets a file
/// move by <c>git mv</c> alone, and it is the only thing that stops the folders drifting back apart once they
/// are agreed. Files that declare no namespace at all — assembly attributes, test-framework hooks — are
/// outside the rule rather than exceptions to it, so they are skipped rather than listed.
/// The same class carries the other half of the convention: what a file may hold, and what it must be called.
/// </summary>
public sealed class NamespaceFolderConventionTests
{
    /// <summary>
    /// Files whose namespace deliberately contradicts their folder, each because something outside the
    /// project reads that namespace. The list is asserted to stay accurate: an exception that no longer
    /// applies weakens the guard silently, which is the failure mode an allow-list has.
    /// </summary>
    private static readonly IReadOnlyDictionary<string, string> Exceptions = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        // The compiler only recognises the init-accessor marker under this exact name.
        ["src/BookDB.Contracts/IsExternalInit.cs"] = "System.Runtime.CompilerServices",

        // Impersonates the library's own exception type: the D-Bus shutdown path matches on the qualified name.
        ["tests/BookDB.Desktop.Tests/Startup/TestDBusException.cs"] = "Tmds.DBus.Protocol",
    };

    private static readonly Regex NamespaceDeclaration =
        new(@"^\s*namespace\s+(?<name>[A-Za-z_][A-Za-z0-9_.]*)", RegexOptions.Multiline | RegexOptions.Compiled);

    /// <summary>
    /// Top-level public types only. Namespaces here are file-scoped, so a declaration in column zero is at
    /// the top level and an indented one is nested — and nested types are deliberately out of scope, since
    /// a private DTO belongs beside the thing that returns it.
    /// </summary>
    private static readonly Regex PublicTypeDeclaration = new(
        @"^public\s+(?:(?:sealed|abstract|static|partial|readonly|ref)\s+)*"
        + @"(?:record\s+struct|record\s+class|class|record|enum|interface|struct)\s+(?<name>[A-Za-z_]\w*)",
        RegexOptions.Multiline | RegexOptions.Compiled);

    private const int MaxPublicTypesPerFile = 4;

    /// <summary>
    /// The other half of the convention: a file holding several public types must be named after one of
    /// them, and must not grow into a filing cabinet. Both halves are load-bearing, and each one alone lets
    /// a real case through. The name rule alone would have kept <c>LookupManagementService.cs</c> at seven
    /// types, because one of them did match the filename; the ceiling alone would have let
    /// <c>ImportModels.cs</c> — named after nothing it contains — sit at four. Files with a single public
    /// type are outside the rule, which is what lets a partial class span as many files as it needs.
    /// </summary>
    [Fact]
    public void EveryFile_IsNamedAfterOneOfItsPublicTypes_AndIsNotAFilingCabinet()
    {
        var offenders = new List<string>();

        foreach (var (relativePath, file) in EnumerateSourceFiles())
        {
            var names = PublicTypeDeclaration.Matches(File.ReadAllText(file))
                .Select(match => match.Groups["name"].Value)
                .ToList();

            if (names.Count <= 1)
                continue;

            if (names.Count > MaxPublicTypesPerFile)
            {
                offenders.Add($"{relativePath}: {names.Count} public types, at most {MaxPublicTypesPerFile} allowed " +
                    $"({string.Join(", ", names)})");
            }
            else if (!names.Contains(Path.GetFileNameWithoutExtension(relativePath), StringComparer.Ordinal))
            {
                offenders.Add($"{relativePath}: declares {string.Join(", ", names)} but is named after none of them");
            }
        }

        Assert.True(offenders.Count == 0,
            "A file with several public types must be named after one of them and hold at most " +
            $"{MaxPublicTypesPerFile}. Offending files:" +
            Environment.NewLine + string.Join(Environment.NewLine, offenders));
    }

    [Fact]
    public void EveryFile_DeclaresTheNamespaceItsFolderNames()
    {
        var offenders = new List<string>();

        foreach (var (relativePath, file) in EnumerateSourceFiles())
        {
            var declared = DeclaredNamespace(file);
            if (declared is null || Exceptions.ContainsKey(relativePath))
                continue;

            var expected = ExpectedNamespace(relativePath);
            if (!string.Equals(declared, expected, StringComparison.Ordinal))
                offenders.Add($"{relativePath}: declared '{declared}', folder names '{expected}'");
        }

        Assert.True(offenders.Count == 0,
            "A file's namespace must be its folder path. Offending files:" +
            Environment.NewLine + string.Join(Environment.NewLine, offenders));
    }

    [Fact]
    public void EveryException_StillApplies()
    {
        var stale = new List<string>();

        foreach (var (relativePath, expectedNamespace) in Exceptions)
        {
            var file = Path.Combine(RepoRoot.Path, relativePath.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(file))
            {
                stale.Add($"{relativePath}: no longer exists");
                continue;
            }

            var declared = DeclaredNamespace(file);
            if (!string.Equals(declared, expectedNamespace, StringComparison.Ordinal))
                stale.Add($"{relativePath}: excepted as '{expectedNamespace}' but declares '{declared}'");
        }

        Assert.True(stale.Count == 0,
            "An exception that no longer applies hides a real violation. Remove it:" +
            Environment.NewLine + string.Join(Environment.NewLine, stale));
    }

    private static IEnumerable<(string RelativePath, string FullPath)> EnumerateSourceFiles()
    {
        var root = RepoRoot.Path;

        foreach (var area in new[] { "src", "tests" })
        {
            var areaDir = Path.Combine(root, area);
            foreach (var file in SourceFiles.Under(areaDir, "*.cs"))
            {
                yield return (Path.GetRelativePath(root, file).Replace('\\', '/'), file);
            }
        }
    }

    private static string? DeclaredNamespace(string file)
    {
        var match = NamespaceDeclaration.Match(File.ReadAllText(file));
        return match.Success ? match.Groups["name"].Value : null;
    }

    private static string ExpectedNamespace(string relativePath)
    {
        // src/<Project>/A/B/File.cs -> <Project>.A.B, the project directory being the root namespace.
        var segments = relativePath.Split('/');
        var project = segments[1];
        var folders = segments.Skip(2).Take(segments.Length - 3);

        return string.Join('.', new[] { project }.Concat(folders));
    }
}
