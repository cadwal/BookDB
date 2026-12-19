using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using BookDB.Mobile.Platform;
using BookDB.TestSupport;
using Xunit;

namespace BookDB.Mobile.Tests;

/// <summary>
/// What this suite can say about the Android head without building it.
/// <para>
/// The head is not in <c>BookDB.slnx</c> — the desktop matrix builds on runners with no Android workload —
/// so <c>dotnet test BookDB.slnx</c> never compiles it. Everything that does is either manual
/// (<c>scripts/build-mobile.ps1</c>) or too late: the <c>android-apk</c> CI job runs only on the public
/// mirror, which the work reaches after it is pushed, and <c>release.yml</c>'s <c>build-android</c> is
/// <c>continue-on-error</c>. So a rename on this side can leave the phone uncompilable and every gate that
/// runs before a push stays green.
/// </para>
/// <para>
/// These read the head as text and check it against the shared assembly this suite has actually loaded.
/// That covers the seam between the two projects — the part this repo's own refactoring breaks. It does not
/// cover the head's use of the Android SDK; only a real build does that, and these tests are not a reason
/// to stop running one.
/// </para>
/// </summary>
public sealed class AndroidHeadTests
{
    private static readonly Regex UsingOfSharedApp =
        new(@"^using\s+(?<ns>BookDB\.Mobile(?:\.\w+)*)\s*;", RegexOptions.Multiline | RegexOptions.Compiled);

    private static readonly Regex BaseList =
        new(@"\b(?:class|record)\s+\w+\s*(?:<[^>\r\n]*>)?\s*:(?<bases>[^{;]*)", RegexOptions.Compiled);

    private static readonly Regex TypeDeclaration =
        new(@"\b(?:class|interface|record|enum|struct)\s+(?<name>[A-Za-z_]\w*)", RegexOptions.Compiled);

    [Fact]
    public void EveryUsingOfTheSharedApp_NamesANamespaceThatExists()
    {
        var namespaces = SharedTypes().Select(t => t.Namespace).Where(n => n is not null).ToHashSet(StringComparer.Ordinal);
        var offenders = new List<string>();

        foreach (var (file, text) in HeadFiles())
        {
            foreach (Match match in UsingOfSharedApp.Matches(text))
            {
                var declared = match.Groups["ns"].Value;
                if (declared != HeadNamespace && !namespaces.Contains(declared))
                    offenders.Add($"{file}: using {declared};");
            }
        }

        Assert.True(offenders.Count == 0,
            "The Android head imports a namespace the shared app no longer has. It will not compile — " +
            "a folder moved here and the head did not follow:" +
            Environment.NewLine + string.Join(Environment.NewLine, offenders));
    }

    [Fact]
    public void EverySharedTypeTheHeadUses_IsReachableFromItsUsings()
    {
        // Only names that identify one shared type. An ambiguous simple name is resolved by rules this
        // test does not model, so it has nothing to say about one.
        var byName = SharedTypes()
            .Where(t => t.Namespace is not null)
            .GroupBy(t => t.Name, StringComparer.Ordinal)
            .Where(g => g.Select(t => t.Namespace).Distinct(StringComparer.Ordinal).Count() == 1)
            .ToDictionary(g => g.Key, g => g.First().Namespace!, StringComparer.Ordinal);

        var offenders = new List<string>();

        foreach (var (file, text) in HeadFiles())
        {
            var code = WithoutCommentsAndStrings(text);
            var imported = UsingOfSharedApp.Matches(text).Select(m => m.Groups["ns"].Value).ToHashSet(StringComparer.Ordinal);

            // A file sees the namespaces enclosing its own without importing them.
            imported.Add("BookDB.Mobile");
            imported.Add(HeadNamespace);

            var declaredHere = TypeDeclaration.Matches(code).Select(m => m.Groups["name"].Value).ToHashSet(StringComparer.Ordinal);
            var baseTypes = BaseTypeNames(code);

            foreach (var (name, ns) in byName)
            {
                if (declaredHere.Contains(name) || imported.Contains(ns))
                    continue;

                if (baseTypes.Contains(name) || UsedAsAType(code, name))
                    offenders.Add($"{file}: uses {name}, which is in {ns}");
            }
        }

        Assert.True(offenders.Count == 0,
            "The Android head uses a shared type without importing where it now lives:" +
            Environment.NewLine + string.Join(Environment.NewLine, offenders));
    }

    [Fact]
    public void EverySeamTheSharedAppLeavesOpen_IsFilledByTheHead()
    {
        // An interface the shared app declares and never implements is a seam it expects the platform to
        // fill — the camera, the scanners, the device's own settings. The head is the only thing that fills
        // them, and nothing else in this suite would notice if it stopped.
        var shared = SharedTypes().ToList();
        var implementedInShared = shared
            .SelectMany(t => t.GetInterfaces())
            .Select(i => i.Name)
            .ToHashSet(StringComparer.Ordinal);

        var seams = shared
            .Where(t => t.IsInterface && t.IsPublic && !implementedInShared.Contains(t.Name))
            .Select(t => t.Name)
            .ToHashSet(StringComparer.Ordinal);

        var implementedInHead = HeadFiles()
            .SelectMany(f => BaseTypeNames(WithoutCommentsAndStrings(f.Text)))
            .ToHashSet(StringComparer.Ordinal);

        var unfilled = seams.Where(s => !implementedInHead.Contains(s)).OrderBy(s => s, StringComparer.Ordinal).ToList();

        Assert.True(unfilled.Count == 0,
            "The shared app declares a platform seam that nothing implements — not here, and not in the " +
            "Android head, which is the only place that can:" +
            Environment.NewLine + string.Join(Environment.NewLine, unfilled));

        Assert.NotEmpty(seams);
    }

    private const string HeadNamespace = "BookDB.Mobile.Android";

    private static HashSet<string> BaseTypeNames(string code) =>
        BaseList.Matches(code)
            .SelectMany(m => m.Groups["bases"].Value.Split(',', StringSplitOptions.TrimEntries))
            .Select(b => b.Split('<')[0].Split('.')[^1].Trim())
            .Where(b => b.Length > 0)
            .ToHashSet(StringComparer.Ordinal);

    /// <summary>
    /// Whether the name is used where only a type can appear. A bare mention is not enough to go on: the
    /// head derives from Android classes whose inherited members collide with names the shared app also
    /// uses for types — <c>Activity.Resources</c> against <c>Mobile.Localization.Resources</c> — and text
    /// cannot tell those apart. Positions a member reference can never occupy can be read with confidence.
    /// </summary>
    private static bool UsedAsAType(string code, string name)
    {
        var n = Regex.Escape(name);

        return Regex.IsMatch(code, $@"(?<![\w.]){n}\s*\??\s+[A-Za-z_]\w*\s*[=;,){{]")   // a declaration
            || Regex.IsMatch(code, $@"(?<![\w.])new\s+{n}\s*[({{<]")                     // a construction
            || Regex.IsMatch(code, $@"(?<![\w.])typeof\s*\(\s*{n}\s*\)")                 // a typeof
            || Regex.IsMatch(code, $@"[<,]\s*{n}\s*[,>]")                                // a type argument
            || Regex.IsMatch(code, $@"\(\s*{n}\s*\)\s*[\w(@]");                          // a cast
    }

    private static IEnumerable<Type> SharedTypes() => typeof(IMobilePlatform).Assembly.GetTypes();

    private static IEnumerable<(string File, string Text)> HeadFiles()
    {
        var head = Path.Combine(RepoRoot.Path, "src", "BookDB.Mobile.Android");

        // SourceFiles skips obj/, which holds generated sources (the Android resource designer, assembly
        // attributes) written by the build this test exists because it cannot run.
        foreach (var path in SourceFiles.Under(head, "*.cs"))
        {
            var relative = Path.GetRelativePath(head, path).Replace('\\', '/');
            yield return (relative, File.ReadAllText(path));
        }
    }

    private static string WithoutCommentsAndStrings(string text)
    {
        text = Regex.Replace(text, @"/\*.*?\*/", " ", RegexOptions.Singleline);
        text = Regex.Replace(text, @"//.*$", " ", RegexOptions.Multiline);
        return Regex.Replace(text, @"@?""(?:[^""\\\r\n]|\\.)*""", @"""""");
    }
}
