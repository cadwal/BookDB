using System;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using SkiaSharp;
using Xunit;

namespace BookDB.Desktop.Tests;

/// <summary>
/// The managed <c>SkiaSharp</c> package and the native <c>libSkiaSharp</c> are versioned separately, and on
/// Linux the native one comes from <c>SkiaSharp.NativeAssets.Linux</c>, which Avalonia pins on its own. A
/// package that raises the managed side alone (2026-08-30: managed 4.148 over native 3.119) restores and
/// builds clean everywhere and fails only at runtime, in every test that draws, on the one platform whose
/// natives lagged. This names that split in one line instead.
/// </summary>
public sealed class SkiaSharpNativeVersionTests
{
    [Fact]
    public void TheLoadedNativeLibraryIsTheOneTheManagedSkiaSharpRequires()
    {
        // Reading the native version loads libSkiaSharp without touching SKObject, whose static
        // constructor throws on a mismatch before anything could describe it.
        var loaded = SkiaSharpVersion.Native;
        var required = SkiaSharpVersion.NativeMinimum;

        // SkiaSharp's own rule: the same Skia milestone, at least the managed side's minimum.
        var compatible = loaded.Major == required.Major && loaded >= required;

        Assert.True(compatible,
            $"Managed SkiaSharp {ManagedVersion()} requires native libSkiaSharp {required.Major}.x " +
            $"(at least {required}), but the process loaded {loaded} from {LoadedNativePath()}.");
    }

    private static string ManagedVersion()
    {
        var assembly = typeof(SKObject).Assembly;
        return assembly.GetCustomAttribute<AssemblyFileVersionAttribute>()?.Version
            ?? assembly.GetName().Version?.ToString()
            ?? "(unknown)";
    }

    private static string LoadedNativePath()
    {
        using var process = Process.GetCurrentProcess();
        return process.Modules.Cast<ProcessModule>()
            .Select(module => module.FileName)
            .FirstOrDefault(path => path.Contains("libSkiaSharp", StringComparison.OrdinalIgnoreCase))
            ?? "(a module the process does not list)";
    }
}
