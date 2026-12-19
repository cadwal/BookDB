using System;
using System.Threading;
using System.Threading.Tasks;
using BookDB.Models.Results;

namespace BookDB.Logic.Library;

public interface ICsvArchiveRestoreService
{
    /// <param name="archivePath">The CSV archive to restore from.</param>
    /// <param name="safetyBackupFolder">Where the safety export of the existing data is written first.</param>
    /// <param name="progress">Receives restore progress.</param>
    /// <param name="target">
    /// An alternative target to restore into (with its own resync and safety-backup service) — e.g. the backend the
    /// backup came from, taken from its config.json. When null the active backend (the engine's own services) is used.
    /// </param>
    /// <param name="ct">Cancels the restore.</param>
    /// <remarks>
    /// A restore always replaces: the target's catalog tables are emptied before import (after a safety export),
    /// because the archive preserves primary keys exactly, so importing on top of existing rows would collide.
    /// Combining libraries is the Import feature's job, not restore.
    /// </remarks>
    Task<RestoreResult> RestoreAsync(
        string archivePath, string safetyBackupFolder,
        IProgress<MigrationProgress>? progress = null, RestoreTargetServices? target = null,
        CancellationToken ct = default);
}
