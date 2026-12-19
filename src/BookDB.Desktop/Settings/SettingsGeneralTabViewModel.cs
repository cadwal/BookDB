using System;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using BookDB.Desktop.Books;
using BookDB.Desktop.Library;
using BookDB.Desktop.Localization;
using BookDB.Logic.Books;
using BookDB.Logic.Lookups;
using CommunityToolkit.Mvvm.ComponentModel;
using Serilog;

namespace BookDB.Desktop.Settings;

public sealed partial class SettingsGeneralTabViewModel : ObservableObject
{
    private readonly ISettingsService _settingsService;
    private readonly ILookupService _lookupService;
    private readonly IBootstrapConfigService _bootstrapConfig;
    private readonly IDefaultCurrencyService _defaultCurrencyService;
    private string? _storedDefaultCurrency;

    private string _loadedLanguageCode = "en";

    /// <summary>True when the user picked a language different from the one loaded — a restart-requiring change.</summary>
    public bool LanguageChanged => SelectedLanguage is not null && SelectedLanguage.CultureName != _loadedLanguageCode;

    [ObservableProperty]
    private int? _defaultCollectionId;

    public ObservableCollection<CollectionItem> Collections { get; } = [];

    [ObservableProperty]
    private LanguageOption? _selectedLanguage;

    [ObservableProperty]
    private bool _updateCheckEnabled = true;

    public ObservableCollection<LanguageOption> AvailableLanguages { get; } = [];

    /// <summary>The library's default currency, an ISO 4217 code; empty, with the region's suggested, until one is stored.</summary>
    public CurrencyField DefaultCurrency { get; } = new() { AccessibleName = Resources.Settings_General_DefaultCurrency };

    public SettingsGeneralTabViewModel(
        ISettingsService settingsService,
        ILookupService lookupService,
        IBootstrapConfigService bootstrapConfig,
        IDefaultCurrencyService defaultCurrency,
        bool isStoreInstall = false)
    {
        _settingsService = settingsService;
        _lookupService = lookupService;
        _bootstrapConfig = bootstrapConfig;
        _defaultCurrencyService = defaultCurrency;
        IsStoreInstall = isStoreInstall;
    }

    /// <summary>A Store install is updated by the Store, which this tab says in place of an update setting.</summary>
    public bool IsStoreInstall { get; }

    public async Task LoadAsync(CancellationToken ct = default)
    {
        try
        {
            var idStr = await _settingsService.GetAsync(DefaultCollectionSetting.Key, ct);
            DefaultCollectionId = DefaultCollectionSetting.Parse(idStr);

            _storedDefaultCurrency = await _defaultCurrencyService.GetStoredAsync(ct);
            var defaultCurrency = await _defaultCurrencyService.GetAsync(ct);
            DefaultCurrency.Load(_storedDefaultCurrency);
            DefaultCurrency.Suggestion = _storedDefaultCurrency is null ? defaultCurrency : null;
            DefaultCurrency.ListFirst(defaultCurrency is null ? [] : [defaultCurrency]);

            var collections = await _lookupService.GetCollectionsAsync(ct);
            Collections.Clear();
            foreach (var c in collections)
                Collections.Add(new CollectionItem(c.CollectionId, c.Name));

            // Populate available languages via satellite directory scan
            AvailableLanguages.Clear();
            AvailableLanguages.Add(new LanguageOption("en", "English"));
            var assemblyDir = Path.GetDirectoryName(
                Assembly.GetExecutingAssembly().Location) ?? "";
            try
            {
                foreach (var dir in Directory.EnumerateDirectories(assemblyDir))
                {
                    var satellitePath = Path.Combine(dir, "BookDB.Desktop.resources.dll");
                    if (File.Exists(satellitePath))
                    {
                        var code = Path.GetFileName(dir);
                        var nativeName = CultureInfo.GetCultureInfo(code).NativeName;
                        var displayName = string.IsNullOrEmpty(nativeName)
                            ? code
                            : char.ToUpperInvariant(nativeName[0]) + nativeName[1..];
                        AvailableLanguages.Add(new LanguageOption(code, displayName));
                    }
                }
            }
            catch { /* read-only directory or scan error — show only "en" */ }

            var config = _bootstrapConfig.Load();
            UpdateCheckEnabled = config.UpdateCheckEnabled;
            // With nothing stored, startup took the system's language: it stays selected, or saving any other
            // setting would store English.
            var language = config.Language ?? CultureInfo.CurrentUICulture.Name;
            SelectedLanguage = AvailableLanguages.FirstOrDefault(l => l.CultureName == language)
                ?? AvailableLanguages[0];
            _loadedLanguageCode = SelectedLanguage.CultureName;
        }
        catch (Exception ex)
        {
            Log.Error(ex, "SettingsGeneralTabViewModel: LoadAsync failed");
        }
    }

    /// <summary>False, with the error shown on the box, while the default currency is not a code.</summary>
    public bool ValidateForSave()
    {
        DefaultCurrency.Leave();
        return DefaultCurrency.IsValid;
    }

    public async Task SaveAsync(CancellationToken ct = default)
    {
        try
        {
            await _settingsService.SetAsync(
                DefaultCollectionSetting.Key,
                DefaultCollectionSetting.Format(DefaultCollectionId),
                ct);

            // Written only when chosen: until then the region stands in, and saving the tab on another machine must
            // not pin that machine's region into the library
            if (DefaultCurrency is { IsValid: true, Code: { } currency } && currency != _storedDefaultCurrency)
            {
                await _defaultCurrencyService.SetAsync(currency, ct);
                _storedDefaultCurrency = currency;
            }

            // config.json owns the language and the update check, not the Settings table (unlike
            // DefaultCollectionId above)
            var cultureName = SelectedLanguage?.CultureName;
            var updateCheckEnabled = UpdateCheckEnabled;
            _bootstrapConfig.Update(c =>
            {
                if (cultureName is not null) c.Language = cultureName;
                c.UpdateCheckEnabled = updateCheckEnabled;
            });
        }
        catch (Exception ex)
        {
            Log.Error(ex, "SettingsGeneralTabViewModel: SaveAsync failed");
        }
    }
}
