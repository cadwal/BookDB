using System;

namespace BookDB.Data;

public enum DatabaseUpgradeFailure
{
    /// <summary>A migration script failed.</summary>
    MigrationFailed,

    /// <summary>The copy taken before the upgrade could not be written, so no script was run.</summary>
    CopyNotWritten,
}

/// <summary>
/// The schema upgrade did not complete. It carries what the user needs to recover, so the shell words the
/// message from resources instead of showing the engine's English text.
/// </summary>
public sealed class DatabaseUpgradeFailedException : InvalidOperationException
{
    public DatabaseUpgradeFailedException(
        DatabaseUpgradeFailure failure, string? preUpgradeCopyPath, string? folderPath, Exception? innerException)
        : base(BuildMessage(failure, preUpgradeCopyPath, folderPath, innerException), innerException)
    {
        Failure = failure;
        PreUpgradeCopyPath = preUpgradeCopyPath;
        FolderPath = folderPath;
    }

    public DatabaseUpgradeFailure Failure { get; }

    /// <summary>The copy of the library from just before the upgrade, when one was taken.</summary>
    public string? PreUpgradeCopyPath { get; }

    /// <summary>The folder the copy was to be written to, set when <see cref="Failure"/> is <see cref="DatabaseUpgradeFailure.CopyNotWritten"/>.</summary>
    public string? FolderPath { get; }

    /// <summary>The cause's text, which the user-facing message appends.</summary>
    public string Detail => InnerException?.Message ?? string.Empty;

    private static string BuildMessage(
        DatabaseUpgradeFailure failure, string? copyPath, string? folderPath, Exception? inner)
    {
        var detail = inner?.Message ?? string.Empty;
        return failure == DatabaseUpgradeFailure.CopyNotWritten
            ? $"Database upgrade not started: the copy of the library could not be written to {folderPath}: {detail}"
            : copyPath is null
                ? $"Database upgrade failed: {detail}"
                : $"Database upgrade failed (the library from just before the upgrade is at {copyPath}): {detail}";
    }
}
