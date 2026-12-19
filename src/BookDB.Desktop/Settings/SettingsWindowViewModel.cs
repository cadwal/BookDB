using System;
using System.Threading;
using System.Threading.Tasks;
using BookDB.Data.Interfaces;
using BookDB.Desktop.Companion;
using BookDB.Desktop.Library;
using BookDB.Desktop.Localization;
using BookDB.Desktop.Messages;
using BookDB.Desktop.Startup;
using BookDB.Desktop.UpdateCheck;
using BookDB.Desktop.Windows;
using BookDB.Logic.Books;
using BookDB.Logic.Lookups;
using BookDB.Models.Interfaces;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Serilog;

namespace BookDB.Desktop.Settings;

public sealed partial class SettingsWindowViewModel : ObservableObject
{
    private readonly IApplicationRestartService _restartService;
    private readonly IMessenger _messenger;

    public Action<bool?>? CloseDialog { get; set; }

    [ObservableProperty]
    private int _selectedTabIndex;

    // Sub-VMs — constructed here, NOT registered in DI (same as ManageLookupsViewModel)
    public SettingsGeneralTabViewModel GeneralTab { get; }
    public SettingsBrowseTabViewModel BrowseTab { get; }
    public SettingsLookupTabViewModel LookupTab { get; }
    public SettingsImportTabViewModel ImportTab { get; }
    public SettingsAdvancedTabViewModel AdvancedTab { get; }
    public SettingsApplicationAccessTabViewModel ApplicationAccessTab { get; }
    public SettingsAppearanceTabViewModel AppearanceTab { get; }
    public SettingsCompanionTabViewModel CompanionTab { get; }
    public DatabaseSettingsViewModel DatabaseTab { get; }

    public SettingsWindowViewModel(
        ISettingsService settingsService,
        ILookupService lookupService,
        IFilePickerService filePickerService,
        IShortcutService shortcutService,
        IBootstrapConfigService bootstrapConfig,
        SecretStoreAvailability secretStoreAvailability,
        IPostgresConnectionProber connectionProber,
        IMySqlConnectionProber mySqlConnectionProber,
        ISecretStore secretStore,
        IApplicationRestartService restartService,
        IBackupStrategy backupStrategy,
        IMessenger messenger,
        IWindowService windowService,
        CompanionHostManager companionHostManager,
        IInstallChannelProvider installChannelProvider,
        AppDataLocation location,
        IDefaultCurrencyService defaultCurrency)
    {
        var isStoreInstall = installChannelProvider.Current == InstallChannel.Store;

        _restartService  = restartService;
        _messenger       = messenger;

        GeneralTab  = new SettingsGeneralTabViewModel(settingsService, lookupService, bootstrapConfig, defaultCurrency, isStoreInstall);
        BrowseTab   = new SettingsBrowseTabViewModel(settingsService);
        LookupTab   = new SettingsLookupTabViewModel(settingsService);
        ImportTab   = new SettingsImportTabViewModel(settingsService, filePickerService);
        AdvancedTab = new SettingsAdvancedTabViewModel(
            settingsService, filePickerService, bootstrapConfig, location,
            supportsFileBackup: backupStrategy.SupportsFileBackup);
        ApplicationAccessTab = new SettingsApplicationAccessTabViewModel(shortcutService, isStoreInstall);
        AppearanceTab = new SettingsAppearanceTabViewModel(bootstrapConfig);
        CompanionTab = new SettingsCompanionTabViewModel(companionHostManager, windowService, isStoreInstall);
        DatabaseTab = new DatabaseSettingsViewModel(
            bootstrapConfig, secretStoreAvailability, connectionProber, mySqlConnectionProber, secretStore,
            windowService);
    }

    public async Task InitializeAsync(CancellationToken ct = default)
    {
        try
        {
            await GeneralTab.LoadAsync(ct);
            await BrowseTab.LoadAsync(ct);
            await LookupTab.LoadAsync(ct);
            await ImportTab.LoadAsync(ct);
            await AdvancedTab.LoadAsync(ct);
            await ApplicationAccessTab.LoadAsync();
            await AppearanceTab.LoadAsync();
            CompanionTab.Load();
            await DatabaseTab.LoadAsync();
        }
        catch (Exception ex)
        {
            Log.Error(ex, "SettingsWindowViewModel: InitializeAsync failed");
        }
    }

    // Tab order in SettingsWindow.axaml; Save focuses one of these to surface a blocking error.
    private const int GeneralTabIndex = 0;
    private const int CompanionTabIndex = 7;
    private const int DatabaseTabIndex = 8;

    /// <summary>Pre-selects the Database tab (e.g. when Settings is opened from the empty-state "Connect to a database" action).</summary>
    public void ShowDatabaseTab() => SelectedTabIndex = DatabaseTabIndex;

    [RelayCommand]
    private async Task SaveAsync()
    {
        // A backend/connection change is config.json-only and forces a restart. It is handled on its own path:
        // the per-database preference tabs target the current backend — which may be the unreachable server the
        // user is switching away from — and are re-read from the new backend after the restart, so they are
        // skipped. This keeps Save from hanging on writes to a dead database during outage recovery.
        if (DatabaseTab.IsDirty)
        {
            if (!DatabaseTab.ValidateForSave())
            {
                SelectedTabIndex = DatabaseTabIndex;
                return;
            }
            try
            {
                await DatabaseTab.SaveAsync();
                _messenger.Send(new SettingsSavedMessage());
                if (DatabaseTab.DbChanged
                    && await _restartService.ConfirmRestartAsync(Resources.Settings_RestartConfirm_Body))
                {
                    await _restartService.RestartAsync(ShutdownLibraryWork.SettingsAndBackup); // replaces the process
                    return;
                }
                CloseDialog?.Invoke(true);
            }
            catch (Exception ex)
            {
                Log.Error(ex, "SettingsWindowViewModel: SaveAsync (backend switch) failed");
            }
            return;
        }

        if (!GeneralTab.ValidateForSave())
        {
            SelectedTabIndex = GeneralTabIndex;
            return;
        }

        if (!CompanionTab.ValidateForSave())
        {
            SelectedTabIndex = CompanionTabIndex;
            return;
        }

        try
        {
            await GeneralTab.SaveAsync();
            await BrowseTab.SaveAsync();
            await LookupTab.SaveAsync();
            await ImportTab.SaveAsync();
            await AdvancedTab.SaveAsync();
            await ApplicationAccessTab.SaveAsync();
            await AppearanceTab.SaveAsync();
            await CompanionTab.SaveAsync();
            _messenger.Send(new SettingsSavedMessage());

            // A companion that was asked to start but couldn't (almost always the port in use) keeps the dialog
            // open on its tab so the inline error is seen — the toggle stays on so the user can change the port.
            if (CompanionTab.StartFailed)
            {
                SelectedTabIndex = CompanionTabIndex;
                return;
            }

            // Language and log level are read once at startup, so each only takes effect after a restart. Theme is
            // no longer here: AppearanceTab.SaveAsync applies the flavour to the running app immediately.
            var restartNeeded = GeneralTab.LanguageChanged || AdvancedTab.LogLevelChanged;
            // Asked before the dialog closes: opened because the server could not be reached at startup, its closing
            // brings the connection failure back, over the question.
            if (restartNeeded && await _restartService.ConfirmRestartAsync(Resources.Settings_RestartConfirm_Body))
            {
                await _restartService.RestartAsync(ShutdownLibraryWork.SettingsAndBackup);
                return;
            }
            CloseDialog?.Invoke(true);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "SettingsWindowViewModel: SaveAsync failed");
        }
    }

    [RelayCommand]
    private void Close() => CloseDialog?.Invoke(false);
}
