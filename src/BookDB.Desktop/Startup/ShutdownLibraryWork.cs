namespace BookDB.Desktop.Startup;

/// <summary>What a shutdown still writes for the open library.</summary>
public enum ShutdownLibraryWork
{
    /// <summary>The window's settings, then the auto-backup by its usual rule: a close, or a restart from Settings.</summary>
    SettingsAndBackup,

    /// <summary>The window's settings only: a move leaves the library, and took a safety backup before it began.</summary>
    Settings,

    /// <summary>
    /// Nothing: a restore has just replaced the library, so the window's settings are the old library's, or the
    /// library was never shown.
    /// </summary>
    Nothing,
}
