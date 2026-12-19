using System;
using System.IO;

namespace BookDB.Desktop.Startup;

/// <summary>
/// Resolves where BookDB keeps its files, from <c>--data-dir</c> or <c>BOOKDB_DATA_DIR</c>. Everything
/// per-user lives in that one directory — config, the default library, logs, the companion's certificates
/// and paired devices, and the single-instance lock — so pointing it elsewhere gives a development build
/// its own everything, and lets two builds run at once (the instance lock and its pipe are derived from
/// this path). Without it, a development build shares the installed app's library and would run its
/// migrations against it.
/// </summary>
internal static class DataDirectoryOption
{
    internal const string Argument = "--data-dir";
    internal const string EnvironmentVariable = "BOOKDB_DATA_DIR";

    /// <summary>
    /// The requested directory as an absolute path, or null when neither the argument nor the variable
    /// asks for one. Pure, so the precedence is testable without a process.
    /// </summary>
    /// <exception cref="ArgumentException">
    /// The directory was asked for but cannot be used. Never falls back to the default: a development
    /// build silently opening the installed app's library is the outcome this whole option exists to
    /// prevent, so an unusable value has to stop startup instead.
    /// </exception>
    internal static string? Resolve(string[] args, Func<string, string?> environment)
    {
        var requested = FromArguments(args) ?? Blank(environment(EnvironmentVariable));

        if (requested is null) return null;

        try
        {
            return Path.GetFullPath(requested);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            throw new ArgumentException($"{Argument} is not a usable path: '{requested}'.", ex);
        }
    }

    /// <summary>
    /// Creates <paramref name="directory"/> if it is missing and proves a file can be written in it.
    /// <para>
    /// <see cref="Resolve"/> checks only that the value is a path. One that names a file, or a folder this user
    /// may not write to, used to get past it: the second made startup crash on its first write, and the first
    /// made the single-instance lock fail, which reads as another instance running, so BookDB quit without a
    /// word. Checked here, before the lock, either one stops startup with a message instead.
    /// </para>
    /// </summary>
    /// <exception cref="ArgumentException">The directory cannot be created or written.</exception>
    internal static void EnsureUsable(string directory)
    {
        try
        {
            Directory.CreateDirectory(directory);
            var probe = Path.Combine(directory, $".write-probe-{Guid.NewGuid():N}");
            using (new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose))
            {
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new ArgumentException($"{Argument} cannot be used: '{directory}': {ex.Message}", ex);
        }
    }

    private static string? FromArguments(string[] args)
    {
        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];

            if (arg.StartsWith(Argument + "=", StringComparison.OrdinalIgnoreCase))
                return Blank(arg[(Argument.Length + 1)..])
                       ?? throw new ArgumentException($"{Argument} was given without a path.");

            if (!arg.Equals(Argument, StringComparison.OrdinalIgnoreCase)) continue;

            return (i + 1 < args.Length ? Blank(args[i + 1]) : null)
                   ?? throw new ArgumentException($"{Argument} was given without a path.");
        }

        return null;
    }

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
