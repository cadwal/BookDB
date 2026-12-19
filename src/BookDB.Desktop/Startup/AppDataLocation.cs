using System;
using System.Globalization;
using System.IO;
using BookDB.Data;

namespace BookDB.Desktop.Startup;

/// <summary>
/// The folder every per-user file lives in: <c>config.json</c>, the default library, the logs, the update
/// check's state, the companion's certificates and paired devices, and the single-instance lock. Resolved
/// once, by <see cref="Program"/>, and passed in: only the composition root reads it from <see cref="Program"/>.
/// </summary>
/// <param name="FolderPath">An absolute path.</param>
/// <param name="IsOverride">
/// Whether the folder was asked for (<see cref="DataDirectoryOption"/>) rather than defaulted, so a restart
/// passes it on instead of landing in the default one.
/// </param>
public sealed record AppDataLocation(string FolderPath, bool IsOverride)
{
    /// <summary><c>%AppData%\BookDB</c>, or its equivalent off Windows.</summary>
    public static AppDataLocation UserDefault() => new(
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BookDB"),
        IsOverride: false);

    /// <summary>The folder <c>--data-dir</c> or <c>BOOKDB_DATA_DIR</c> asks for, or the default.</summary>
    /// <exception cref="ArgumentException">One was asked for and is not a usable path.</exception>
    internal static AppDataLocation Resolve(string[] args, Func<string, string?> environment) =>
        DataDirectoryOption.Resolve(args, environment) is { } requested
            ? new AppDataLocation(requested, IsOverride: true)
            : UserDefault();

    public string ConfigPath => Path.Combine(FolderPath, "config.json");

    /// <summary>The SQLite library, which always lives here: a copy elsewhere comes from a backup.</summary>
    public string LibraryPath => Path.Combine(FolderPath, "library.db");

    /// <summary>Where a library's copies from before an upgrade or a repair are kept.</summary>
    public string MaintenanceBackupsFolderPath => Path.Combine(FolderPath, MaintenanceBackupFolder.Name);

    public string UpdateCheckStatePath => Path.Combine(FolderPath, "update-check.json");

    public string LogsFolderPath => Path.Combine(FolderPath, "logs");

    /// <summary>The rolling file sink's pattern; it inserts the date before the extension.</summary>
    public string RollingLogPath => Path.Combine(LogsFolderPath, "bookdb-.log");

    /// <summary>The companion's diagnostic log; its sink adds a number to the name as it rolls.</summary>
    public string CompanionLogPath => Path.Combine(LogsFolderPath, "companion.log");

    /// <summary>The file the rolling sink writes on <paramref name="day"/>.</summary>
    public string LogPathFor(DateTime day) =>
        Path.Combine(LogsFolderPath, $"bookdb-{day.ToString("yyyyMMdd", CultureInfo.InvariantCulture)}.log");
}
