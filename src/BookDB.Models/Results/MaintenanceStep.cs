namespace BookDB.Models.Results;

/// <summary>
/// A progress step reported during maintenance. The maintenance layer stays localization-free and emits these
/// enum values; the Desktop layer maps each to a localized string (with a test that the mapping is exhaustive,
/// so a new step can never silently lack a resource).
/// </summary>
public enum MaintenanceStep
{
    CheckingIntegrity,
    CheckingForeignKeys,
    SafetyBackup,
    Reindex,
    Vacuum,
    Checkpoint,
    NormalizingText,
}
