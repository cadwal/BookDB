namespace BookDB.Models.Results;

/// <summary>Per-table verification: rows in the source vs rows that landed in the target.</summary>
public sealed record MigrationTableResult(MigrationTable Table, long SourceCount, long TargetCount)
{
    public bool Matches => SourceCount == TargetCount;
}
