using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using BookDB.TestSupport;
using Xunit;

namespace BookDB.Desktop.Tests;

/// <summary>
/// What the release workflow promises about one channel's failure and the others. The workflow runs only when a
/// release is cut, so a step or a dependency in the wrong place would be found then. Read as text, by indentation.
/// </summary>
public sealed class ReleaseWorkflowTests
{
    private static readonly Dictionary<string, string> Jobs = ReadJobs();

    [Fact]
    public void AStoreBundleThatCannotBePacked_HoldsBackOnlyTheStore()
    {
        var packing = Assert.Single(Jobs, job => job.Value.Contains("build-msix.ps1", StringComparison.Ordinal)).Key;

        Assert.DoesNotContain(packing, Needs("release"));
        Assert.Contains(packing, Needs("store"));
    }

    [Fact]
    public void ThePhonesPackagesAreKept_BeforePlayCanRefuseTheBundle()
    {
        var android = Jobs["build-android"];
        var play = android.IndexOf("uses: r0adkll/upload-google-play@", StringComparison.Ordinal);
        Assert.True(play > 0);

        Assert.InRange(android.IndexOf("name: android\n", StringComparison.Ordinal), 1, play);
        Assert.InRange(android.IndexOf("name: android-bundle\n", StringComparison.Ordinal), 1, play);
    }

    /// <summary>The release page carries every package a person installs, and neither app bundle: a store's file
    /// beside the installers would look interchangeable with them. The pattern is a glob with one brace group, as
    /// the download action reads it.</summary>
    [Fact]
    public void TheReleasePage_CarriesEveryArtifactButTheAppBundles()
    {
        var pattern = Regex.Match(Jobs["release"], @"(?m)^          pattern: '\{([^}]+)\}'$");
        Assert.True(pattern.Success);
        var globs = pattern.Groups[1].Value.Split(',')
            .Select(glob => new Regex("^" + Regex.Escape(glob).Replace(@"\*", ".*", StringComparison.Ordinal) + "$"))
            .ToList();

        // A matrix expression in a name stands for any text there.
        var uploaded = Regex.Matches(Workflow(), @"uses: actions/upload-artifact@.*\n(?:        .*\n)*?          name: (.+)\n")
            .Select(match => Regex.Replace(match.Groups[1].Value, @"\$\{\{[^}]*\}\}", "x"))
            .ToList();
        var published = uploaded.Where(name => globs.Any(glob => glob.IsMatch(name))).ToList();

        Assert.Contains("msix", uploaded);
        Assert.Contains("android-bundle", uploaded);
        Assert.Equal(uploaded.Except(["msix", "android-bundle"]), published);
    }

    [Fact]
    public void NothingIsBuilt_UntilTheTagIsFoundToBeTheVersionTheCodeCarries()
    {
        var checking = Assert.Single(Jobs, job => job.Value.Contains("Get-Content -Raw Directory.Build.props", StringComparison.Ordinal)).Key;

        var builds = Jobs.Keys.Where(name => name.StartsWith("build-", StringComparison.Ordinal)).ToList();
        Assert.NotEmpty(builds);
        Assert.All(builds, build => Assert.Contains(checking, Needs(build)));
    }

    [Fact]
    public void OnlyTheReleaseJobMayWriteToTheRepository()
    {
        var writers = Jobs.Where(job => job.Value.Contains("contents: write", StringComparison.Ordinal)).Select(job => job.Key);

        Assert.Equal(["release"], writers);
        Assert.Matches(@"(?m)^permissions:\n  contents: read$", Workflow());
    }

    private static string[] Needs(string job)
    {
        var match = Regex.Match(Jobs[job], @"(?m)^    needs: \[?([^\]\n]+)\]?$");
        return match.Success ? match.Groups[1].Value.Split(',', StringSplitOptions.TrimEntries) : [];
    }

    private static Dictionary<string, string> ReadJobs()
    {
        var workflow = Workflow();
        var jobs = workflow[workflow.IndexOf("\njobs:\n", StringComparison.Ordinal)..];
        var headers = Regex.Matches(jobs, @"(?m)^  ([a-z0-9-]+):$");
        return headers.Select((header, index) => (
                Name: header.Groups[1].Value,
                Body: jobs[header.Index..(index + 1 < headers.Count ? headers[index + 1].Index : jobs.Length)]))
            .ToDictionary(job => job.Name, job => job.Body);
    }

    private static string Workflow()
        => File.ReadAllText(Path.Combine(RepoRoot.Path, ".github", "workflows", "release.yml"))
            .Replace("\r\n", "\n", StringComparison.Ordinal);
}
