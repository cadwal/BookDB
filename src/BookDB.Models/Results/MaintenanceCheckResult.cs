using System.Collections.Generic;

namespace BookDB.Models.Results;

/// <summary>Result of a read-only integrity check. Detail lists are always populated for the log.</summary>
public sealed record MaintenanceCheckResult(
    MaintenanceCheckStatus Status,
    IReadOnlyList<string> IntegrityMessages,
    IReadOnlyList<string> ForeignKeyViolations)
{
    /// <summary>The names of the tables the check covered, so the UI can report how many (and which) were checked.
    /// Empty when the engine's check is not table-enumerable.</summary>
    public IReadOnlyList<string> TablesChecked { get; init; } = [];

    /// <summary>Where the check stopped when a table's statement was cut off at its timeout; null when it ran to
    /// the end.</summary>
    public MaintenanceInterruption? Interruption { get; init; }
}
