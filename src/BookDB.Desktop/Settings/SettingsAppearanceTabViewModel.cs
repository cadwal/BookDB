using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using BookDB.Desktop.Library;
using BookDB.Desktop.Localization;
using BookDB.Desktop.Theming;
using CommunityToolkit.Mvvm.ComponentModel;
using Serilog;

namespace BookDB.Desktop.Settings;

public sealed partial class SettingsAppearanceTabViewModel : ObservableObject
{
    private readonly IBootstrapConfigService _bootstrapConfig;

    private ThemeFlavour _loadedFlavour;

    /// <summary>True when the user picked a flavour different from the one loaded — a restart-requiring change.</summary>
    public bool ThemeChanged => SelectedFlavour is not null && SelectedFlavour.Flavour != _loadedFlavour;

    [ObservableProperty]
    private ThemeFlavourOption? _selectedFlavour;

    public ObservableCollection<ThemeFlavourOption> AvailableFlavours { get; } =
    [
        new ThemeFlavourOption(ThemeFlavour.Default,      Resources.Settings_Appearance_Flavour_Default),
        new ThemeFlavourOption(ThemeFlavour.Vibrant,      Resources.Settings_Appearance_Flavour_Vibrant),
        new ThemeFlavourOption(ThemeFlavour.HighContrast, Resources.Settings_Appearance_Flavour_HighContrast),
        new ThemeFlavourOption(ThemeFlavour.Dark,         Resources.Settings_Appearance_Flavour_Dark),
    ];

    public SettingsAppearanceTabViewModel(IBootstrapConfigService bootstrapConfig)
    {
        _bootstrapConfig = bootstrapConfig;
    }

    public Task LoadAsync()
    {
        try
        {
            _loadedFlavour = ThemeSettings.Parse(_bootstrapConfig.Load().UiTheme);
            SelectedFlavour = AvailableFlavours.FirstOrDefault(f => f.Flavour == _loadedFlavour)
                ?? AvailableFlavours.First();
        }
        catch (Exception ex)
        {
            Log.Error(ex, "SettingsAppearanceTabViewModel: LoadAsync failed");
        }
        return Task.CompletedTask;
    }

    public Task SaveAsync()
    {
        try
        {
            if (SelectedFlavour is not null)
            {
                var changed = ThemeChanged;
                _bootstrapConfig.Update(c => c.UiTheme = ThemeSettings.ToStorageValue(SelectedFlavour.Flavour));
                if (changed)
                {
                    // The flavour applies to the running app immediately — no restart. Re-baseline the loaded
                    // flavour so a re-save without a further change is a no-op.
                    ThemeApplier.Apply(SelectedFlavour.Flavour);
                    _loadedFlavour = SelectedFlavour.Flavour;
                }
            }
        }
        catch (Exception ex)
        {
            Log.Error(ex, "SettingsAppearanceTabViewModel: SaveAsync failed");
        }
        return Task.CompletedTask;
    }
}
