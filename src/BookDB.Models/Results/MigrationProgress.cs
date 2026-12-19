namespace BookDB.Models.Results;

/// <summary>A progress tick during migration: the current phase, the table being copied (if any), and its counts.</summary>
public sealed record MigrationProgress(MigrationPhase Phase, MigrationTable? Table, long Copied, long Total);
