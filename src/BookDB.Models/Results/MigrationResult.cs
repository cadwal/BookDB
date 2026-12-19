using System.Collections.Generic;
using System.Linq;

namespace BookDB.Models.Results;

/// <summary>
/// Outcome of a library migration. On failure the target holds partial data (it is never auto-cleaned), so
/// <see cref="FailedTable"/> names where the copy stopped. <see cref="AllCountsMatch"/> gates the
/// "switch active database" option — a mismatch must block it.
/// </summary>
public sealed record MigrationResult(
    MigrationOutcome Outcome,
    IReadOnlyList<MigrationTableResult> Tables,
    MigrationTable? FailedTable,
    string? ErrorMessage)
{
    public bool AllCountsMatch => Outcome == MigrationOutcome.Completed && Tables.All(t => t.Matches);
}
