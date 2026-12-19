using System.Collections.Generic;

namespace BookDB.Models.Results;

/// <summary>Result of the optimize/repair pass.</summary>
public sealed record MaintenanceRepairResult(
    bool Success,
    string? SafetyBackupPath,
    long SizeBeforeBytes,
    long SizeAfterBytes,
    string? ErrorMessage)
{
    /// <summary>The names of the tables the optimize pass covered, so the UI can report how many (and which) were
    /// optimized. Empty when the engine's optimize is not table-enumerable.</summary>
    public IReadOnlyList<string> TablesOptimized { get; init; } = [];

    /// <summary>Where the pass stopped when a table's statement was cut off at its timeout; null when it ran to the
    /// end or failed for another reason. <see cref="ErrorMessage"/> then holds the errors of the tables before it, if any.</summary>
    public MaintenanceInterruption? Interruption { get; init; }
}
