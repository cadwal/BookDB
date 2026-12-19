using System;
using System.Threading;
using System.Threading.Tasks;
using BookDB.Logic.Lookups;
using CommunityToolkit.Mvvm.ComponentModel;
using Serilog;

namespace BookDB.Desktop.Settings;

public sealed partial class SettingsLookupTabViewModel : ObservableObject
{
    private readonly ISettingsService _settingsService;

    [ObservableProperty]
    private bool _librisKbEnabled = true;

    [ObservableProperty]
    private bool _googleBooksEnabled = true;

    [ObservableProperty]
    private string _googleBooksApiKey = string.Empty;

    [ObservableProperty]
    private bool _openLibraryEnabled = true;

    [ObservableProperty]
    private bool _isbnSearchOrgEnabled = true;

    public SettingsLookupTabViewModel(ISettingsService settingsService)
    {
        _settingsService = settingsService;
    }

    public async Task LoadAsync(CancellationToken ct = default)
    {
        try
        {
            LibrisKbEnabled      = ParseBool(await _settingsService.GetAsync("LookupEnabled.LibrisKB",      ct), defaultValue: true);
            GoogleBooksEnabled   = ParseBool(await _settingsService.GetAsync("LookupEnabled.GoogleBooks",  ct), defaultValue: true);
            GoogleBooksApiKey    = await _settingsService.GetAsync("LookupApiKey.GoogleBooks", ct) ?? string.Empty;
            OpenLibraryEnabled   = ParseBool(await _settingsService.GetAsync("LookupEnabled.OpenLibrary",  ct), defaultValue: true);
            IsbnSearchOrgEnabled = ParseBool(await _settingsService.GetAsync("LookupEnabled.IsbnSearchOrg", ct), defaultValue: true);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "SettingsLookupTabViewModel: LoadAsync failed");
        }
    }

    public async Task SaveAsync(CancellationToken ct = default)
    {
        try
        {
            await _settingsService.SetAsync("LookupEnabled.LibrisKB",      LibrisKbEnabled.ToString().ToLowerInvariant(),      ct);
            await _settingsService.SetAsync("LookupEnabled.GoogleBooks",    GoogleBooksEnabled.ToString().ToLowerInvariant(),   ct);
            await _settingsService.SetAsync("LookupApiKey.GoogleBooks",     string.IsNullOrWhiteSpace(GoogleBooksApiKey) ? null : GoogleBooksApiKey.Trim(), ct);
            await _settingsService.SetAsync("LookupEnabled.OpenLibrary",    OpenLibraryEnabled.ToString().ToLowerInvariant(),   ct);
            await _settingsService.SetAsync("LookupEnabled.IsbnSearchOrg",  IsbnSearchOrgEnabled.ToString().ToLowerInvariant(), ct);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "SettingsLookupTabViewModel: SaveAsync failed");
        }
    }

    private static bool ParseBool(string? value, bool defaultValue)
        => value is null ? defaultValue : bool.TryParse(value, out var result) ? result : defaultValue;
}
