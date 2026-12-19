using System;
using System.Threading;
using System.Threading.Tasks;
using BookDB.Models.Progress;

namespace BookDB.Logic.Library;

public interface IBackupService
{
    // Returns the path of the zip file written.
    // explicitFileName: if provided, uses that name exactly (throws if the file already exists); if null, auto-generates and auto-suffixes on conflict.
    // isSafetyBackup: a copy BookDB takes before it changes or replaces the library. It does not count as the user's backup, so the automatic one stays due.
    Task<string> BackupSqliteAsync(string destFolder, CancellationToken ct = default, string? explicitFileName = null, IProgress<ProgressUpdate<BackupProgressStep>>? progress = null, bool isSafetyBackup = false);
    Task<string> BackupCsvArchiveAsync(string destFolder, CancellationToken ct = default, string? explicitFileName = null, IProgress<ProgressUpdate<BackupProgressStep>>? progress = null, bool isSafetyBackup = false);

    /// <summary>True when the active backend supports a file-format (SQLite) backup; false for remote backends,
    /// where only the engine-neutral CSV archive is available. Callers that take their own safety backup must
    /// pick the CSV archive when this is false.</summary>
    bool SupportsFileBackup { get; }
    /// <summary>Restores a SQLite file backup after writing a mandatory safety backup into
    /// <paramref name="safetyBackupFolder"/>; the safety file is named like a manual backup
    /// (bookdb-safety-yyyy-MM-dd.zip) and auto-suffixed on conflict, so it never collides.</summary>
    Task RestoreAsync(string backupZipPath, string safetyBackupFolder, CancellationToken ct = default, IProgress<ProgressUpdate<BackupProgressStep>>? progress = null);
    Task AutoBackupIfEnabledAsync(CancellationToken ct = default, IProgress<ProgressUpdate<BackupProgressStep>>? progress = null);

    /// <summary>
    /// True when auto-backup is configured (the feature is enabled and a destination folder is set),
    /// regardless of whether a backup is actually due right now.
    /// </summary>
    Task<bool> IsAutoBackupEnabledAsync(CancellationToken ct = default);

    /// <summary>
    /// True when an auto-backup should actually run now: configured AND (library data changed this session,
    /// OR no backup has ever run, OR more than the recency threshold has passed since the last one).
    /// Lets the shutdown path show its progress window only when a backup will really happen.
    /// </summary>
    Task<bool> ShouldAutoBackupAsync(CancellationToken ct = default);

    string GetCandidateSqlitePath(string destFolder);
    string GetCandidateCsvArchivePath(string destFolder);
}
