using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using BookDB.Logic.Import;
using BookDB.Logic.Lookups;
using BookDB.Models.Interfaces;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Serilog;

namespace BookDB.Desktop.Settings;

public sealed partial class SettingsImportTabViewModel : ObservableObject
{
    /// <summary>
    /// Default install location of Readerware, which ships the HSQLDB + Java runtime used to read a live
    /// Readerware database. On Windows this is auto-detected from the registry; the user can override via
    /// Browse. See <see cref="Import.ReaderwareInstallLocator"/>.
    /// </summary>
    public static string DefaultReaderwareToolPath => Import.ReaderwareInstallLocator.DefaultToolPath;

    private readonly ISettingsService _settingsService;
    private readonly IFilePickerService _filePickerService;

    public IReadOnlyList<ImportPolicyOption> Policies { get; } = ImportPolicyOption.Create();

    /// <summary>What an import does to a backup book already in the library; the wizard asks again each time.</summary>
    [ObservableProperty]
    private ImportPolicyOption _selectedPolicy;

    [ObservableProperty]
    private string _readerwareToolPath = DefaultReaderwareToolPath;

    public SettingsImportTabViewModel(ISettingsService settingsService, IFilePickerService filePickerService)
    {
        _settingsService = settingsService;
        _filePickerService = filePickerService;
        _selectedPolicy = PolicyOption(ImportPolicy.FillMissing);
    }

    private ImportPolicyOption PolicyOption(ImportPolicy policy) => Policies.First(option => option.Policy == policy);

    [RelayCommand]
    private async Task BrowseReaderwareToolPathAsync()
    {
        var folder = await _filePickerService.PickFolderAsync(Localization.Resources.FilePicker_ChooseReaderwareToolFolder);
        if (!string.IsNullOrEmpty(folder))
            ReaderwareToolPath = folder;
    }

    public async Task LoadAsync(CancellationToken ct = default)
    {
        try
        {
            SelectedPolicy = PolicyOption(ImportPolicies.Parse(await _settingsService.GetAsync(ImportPolicies.SettingKey, ct)));
            ReaderwareToolPath = await _settingsService.GetAsync("Import.ReaderwareToolPath", ct)
                ?? DefaultReaderwareToolPath;
        }
        catch (Exception ex)
        {
            Log.Error(ex, "SettingsImportTabViewModel: LoadAsync failed");
        }
    }

    public async Task SaveAsync(CancellationToken ct = default)
    {
        try
        {
            await _settingsService.SetAsync(ImportPolicies.SettingKey, ImportPolicies.ToSetting(SelectedPolicy.Policy), ct);
            await _settingsService.SetAsync("Import.ReaderwareToolPath", ReaderwareToolPath, ct);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "SettingsImportTabViewModel: SaveAsync failed");
        }
    }
}
