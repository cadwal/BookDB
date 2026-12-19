namespace BookDB.Models.Results;

/// <summary>The stage a library migration is in, for progress reporting.</summary>
public enum MigrationPhase
{
    /// <summary>Emptying the target so copied row counts can be verified against the source.</summary>
    Clearing,

    /// <summary>Copying a table's rows.</summary>
    Copying,

    /// <summary>Resyncing identity sequences after the explicit-key copy.</summary>
    Finalizing,

    /// <summary>Comparing source and target row counts.</summary>
    Verifying,
}
