using System;
using System.Collections.Generic;
using System.IO;
using BookDB.TestSupport;
using Xunit;

namespace BookDB.Desktop.Tests;

/// <summary>
/// Static-analysis tests that scan source files for logging severity contract violations:
///  - No Log.Warning(ex,...) or _logger.LogWarning(ex,...) calls in src/.
///  - BookListViewModel thumbnail/tooltip hot-path catches use Log.Debug.
/// </summary>
public sealed class LogSeverityContractTests
{
    private static string SrcPath() => Path.Combine(RepoRoot.Path, "src");

    private static IEnumerable<string> EnumerateCsFiles(string root)
        => SourceFiles.Under(root, "*.cs");

    [Fact]
    public void NoLogWarningWithExceptionArgument_InSrcDirectory()
    {
        // No Log.Warning(ex, ...) calls anywhere in src/
        var violations = new List<string>();
        foreach (var file in EnumerateCsFiles(SrcPath()))
        {
            var lines = File.ReadAllLines(file);
            for (int i = 0; i < lines.Length; i++)
            {
                var line = lines[i];
                if (line.Contains("Log.Warning(ex,") || line.Contains("Log.Warning(ex ,"))
                    violations.Add($"{file}:{i + 1}: {line.Trim()}");
            }
        }

        Assert.True(violations.Count == 0,
            "Log.Warning(ex,...) found in src/:" + Environment.NewLine +
            string.Join(Environment.NewLine, violations));
    }

    [Fact]
    public void NoLoggerLogWarningWithExceptionArgument_InSrcDirectory()
    {
        // No _logger.LogWarning(ex, ...) calls anywhere in src/ (Logic layer)
        var violations = new List<string>();
        foreach (var file in EnumerateCsFiles(SrcPath()))
        {
            var lines = File.ReadAllLines(file);
            for (int i = 0; i < lines.Length; i++)
            {
                var line = lines[i];
                if (line.Contains("LogWarning(ex,") || line.Contains("LogWarning(ex ,"))
                    violations.Add($"{file}:{i + 1}: {line.Trim()}");
            }
        }

        Assert.True(violations.Count == 0,
            "_logger.LogWarning(ex,...) found in src/:" + Environment.NewLine +
            string.Join(Environment.NewLine, violations));
    }

    [Fact]
    public void BookListThumbnailLoader_ThumbnailAndTooltipCatches_UseLogDebug()
    {
        // Per-thumbnail and per-tooltip catches in BookListThumbnailLoader use Log.Debug
        var loaderPath = Path.Combine(
            SrcPath(), "BookDB.Desktop", "Books", "BookListThumbnailLoader.cs");
        Assert.True(File.Exists(loaderPath),
            $"BookListThumbnailLoader.cs not found at: {loaderPath}");

        var content = File.ReadAllText(loaderPath);

        Assert.Contains(
            "Log.Debug(ex, \"Failed to load thumbnail",
            content);

        Assert.Contains(
            "Log.Debug(ex, \"Failed to load tooltip image",
            content);
    }
}
