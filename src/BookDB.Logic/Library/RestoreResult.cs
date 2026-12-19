using BookDB.Models.Configuration;
using BookDB.Models.Results;

namespace BookDB.Logic.Library;

/// <summary>
/// Restores a CSV archive (the engine-neutral backup format) into the active backend. Takes a safety export of
/// the live database first, then truncates and re-imports inside a single transaction so a mid-restore failure
/// rolls back and leaves the live database untouched. Primary keys and identity sequences are preserved exactly
/// as the migration copy does.
/// </summary>
/// <summary>
/// Outcome of a CSV restore: the per-table data result plus the bootstrap config bundled in the archive (null if
/// the archive predates config bundling). The caller applies the preference keys and confirms the backend/connection
/// keys — the engine never auto-applies config.json.
/// </summary>
public sealed record RestoreResult(MigrationResult Data, BootstrapConfig? ArchivedConfig);
