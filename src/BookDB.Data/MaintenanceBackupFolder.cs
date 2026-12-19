namespace BookDB.Data;

/// <summary>
/// The folder that holds the copies taken before BookDB changes a library it cannot otherwise undo: Maintenance's
/// safety backups and the copy taken before a schema upgrade. It is beside <c>config.json</c>, or beside the database
/// file where the upgrade is given no folder.
/// </summary>
public static class MaintenanceBackupFolder
{
    public const string Name = "maintenance-backups";
}
