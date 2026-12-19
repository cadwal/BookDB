using System.Threading;
using System.Threading.Tasks;
using BookDB.Logic.Lookups;

namespace BookDB.Logic.Library;

/// <summary>
/// The two remembered backup folders. A library that predates the split carries only the old shared
/// <see cref="LegacyKey"/>, which each folder falls back to until it has a value of its own; nothing writes
/// the legacy key any more.
/// </summary>
public static class BackupFolderSettings
{
    public const string ManualKey = "BackupFolder.Manual";
    public const string AutomaticKey = "BackupFolder.Automatic";
    public const string LegacyKey = "LastBackupFolder";

    public static Task<string?> GetManualAsync(ISettingsService settingsService, CancellationToken cancellationToken = default)
        => GetWithFallbackAsync(settingsService, ManualKey, cancellationToken);

    public static Task<string?> GetAutomaticAsync(ISettingsService settingsService, CancellationToken cancellationToken = default)
        => GetWithFallbackAsync(settingsService, AutomaticKey, cancellationToken);

    private static async Task<string?> GetWithFallbackAsync(ISettingsService settingsService, string key, CancellationToken cancellationToken)
    {
        var own = await settingsService.GetAsync(key, cancellationToken);
        return string.IsNullOrWhiteSpace(own) ? await settingsService.GetAsync(LegacyKey, cancellationToken) : own;
    }
}
