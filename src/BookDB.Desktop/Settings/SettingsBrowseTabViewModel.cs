using System;
using System.Threading;
using System.Threading.Tasks;
using BookDB.Logic.Lookups;
using CommunityToolkit.Mvvm.ComponentModel;
using Serilog;

namespace BookDB.Desktop.Settings;

public sealed partial class SettingsBrowseTabViewModel : ObservableObject
{
    private readonly ISettingsService _settingsService;

    [ObservableProperty]
    private bool _isSortNameSelected = true;

    [ObservableProperty]
    private bool _isDisplayNameSelected;

    public SettingsBrowseTabViewModel(ISettingsService settingsService)
    {
        _settingsService = settingsService;
    }

    public async Task LoadAsync(CancellationToken ct = default)
    {
        try
        {
            var label = await _settingsService.GetAsync("AuthorFacetLabel", ct) ?? "SortName";
            IsSortNameSelected    = label != "DisplayName";
            IsDisplayNameSelected = label == "DisplayName";
        }
        catch (Exception ex)
        {
            Log.Error(ex, "SettingsBrowseTabViewModel: LoadAsync failed");
        }
    }

    public async Task SaveAsync(CancellationToken ct = default)
    {
        try
        {
            await _settingsService.SetAsync(
                "AuthorFacetLabel",
                IsDisplayNameSelected ? "DisplayName" : "SortName",
                ct);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "SettingsBrowseTabViewModel: SaveAsync failed");
        }
    }
}
