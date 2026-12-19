using System.Collections.Generic;

namespace BookDB.Models.Results;

/// <summary>
/// Where a maintenance pass stopped when the engine cut a table's statement off at its timeout. A cut statement says
/// nothing about the table's data, so the pass is reported as stopped at <see cref="Table"/> rather than as damage.
/// </summary>
/// <param name="Table">The table whose statement was cut off.</param>
/// <param name="TablesNotReached">The tables after it, which the pass did not touch.</param>
public sealed record MaintenanceInterruption(string Table, IReadOnlyList<string> TablesNotReached);
