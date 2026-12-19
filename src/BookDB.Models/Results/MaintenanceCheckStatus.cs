namespace BookDB.Models.Results;

/// <summary>Overall outcome of a database integrity check.</summary>
public enum MaintenanceCheckStatus
{
    /// <summary>The integrity check returned "ok" and there were no foreign-key violations.</summary>
    Ok,

    /// <summary>The integrity check reported structural problems (real corruption).</summary>
    IntegrityFailed,

    /// <summary>Structure is sound but the foreign-key check found dangling references.</summary>
    ForeignKeyViolations,

    /// <summary>The check stopped at a table whose statement outlasted its timeout, having found no problem before
    /// it; the tables from there on were not checked.</summary>
    Interrupted,
}
