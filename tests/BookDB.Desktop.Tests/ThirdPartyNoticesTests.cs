using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using BookDB.TestSupport;
using Xunit;

namespace BookDB.Desktop.Tests;

/// <summary>
/// The notices every package ships, written by <c>scripts/collect-notices.ps1</c> at publish: a licence text a
/// NuGet package carries must reach them wherever the package keeps it, and a package with no terms at all must
/// stop the publish rather than ship unnoticed. Each test runs the script over a package folder of its own.
/// </summary>
public sealed class ThirdPartyNoticesTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("bookdb-notices-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public async Task TheLicenceFileAPackageDeclares_IsPrinted_WhateverItIsCalled()
    {
        AddPackage("""<license type="file">VendorEULA.txt</license>""", ("VendorEULA.txt", "The vendor's own terms."));

        var (exitCode, output, notices) = await CollectAsync();

        Assert.True(exitCode == 0, output);
        Assert.Contains("--- VendorEULA.txt ---", notices, StringComparison.Ordinal);
        Assert.Contains("The vendor's own terms.", notices, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("ExternalDependencyLicenses/skia.txt")]
    [InlineData("Notices/NOTICES.txt")]
    public async Task ATextInALicenceFolder_IsPrinted(string path)
    {
        AddPackage("""<license type="expression">MIT</license>""", (path, "The terms of something inside."));

        var (exitCode, output, notices) = await CollectAsync();

        Assert.True(exitCode == 0, output);
        Assert.Contains($"--- {path} ---", notices, StringComparison.Ordinal);
        Assert.Contains("The terms of something inside.", notices, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ADeclaredLicenceFileThatIsNotThere_StopsThePublish()
    {
        AddPackage("""<license type="file">VendorEULA.txt</license>""", ("LICENSE", "Another text."));

        var (exitCode, output, _) = await CollectAsync();

        Assert.NotEqual(0, exitCode);
        Assert.Contains("VendorEULA.txt", output, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("<licenseUrl>https://example.org/licence</licenseUrl>")]
    public async Task APackageWithNoLicenceExpressionAndNoText_StopsThePublish(string licence)
    {
        AddPackage(licence);

        var (exitCode, output, _) = await CollectAsync();

        Assert.NotEqual(0, exitCode);
        Assert.Contains("Sample.Package", output, StringComparison.Ordinal);
    }

    private void AddPackage(string licence, params (string Path, string Content)[] files)
    {
        var folder = Path.Combine(_root, "packages", "sample.package", "1.0.0");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "sample.package.nuspec"),
            $"<package><metadata><id>Sample.Package</id><version>1.0.0</version>{licence}</metadata></package>");
        foreach (var (path, content) in files)
        {
            var file = Path.Combine(folder, path);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, content);
        }

        File.WriteAllText(Path.Combine(_root, "packages.txt"), "Sample.Package\t1.0.0\n");
    }

    private async Task<(int ExitCode, string Output, string Notices)> CollectAsync()
    {
        var noticesPath = Path.Combine(_root, "notices.txt");
        var start = new ProcessStartInfo("pwsh") { RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in new[]
                 {
                     "-NoProfile", "-NonInteractive",
                     "-File", Path.Combine(RepoRoot.Path, "scripts", "collect-notices.ps1"),
                     "-PackageList", Path.Combine(_root, "packages.txt"),
                     "-PackageFolders", Path.Combine(_root, "packages"),
                     "-Output", noticesPath,
                 })
        {
            start.ArgumentList.Add(argument);
        }

        Process? process = null;
        try
        {
            process = Process.Start(start);
        }
        catch (Win32Exception)
        {
            Assert.Skip("PowerShell 7 (pwsh) is not installed, and the script needs it.");
        }

        using (process)
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            var output = process!.StandardOutput.ReadToEndAsync(cancellationToken);
            var error = process.StandardError.ReadToEndAsync(cancellationToken);
            await process.WaitForExitAsync(cancellationToken);
            var notices = File.Exists(noticesPath) ? await File.ReadAllTextAsync(noticesPath, cancellationToken) : "";
            return (process.ExitCode, await output + await error, notices);
        }
    }
}
