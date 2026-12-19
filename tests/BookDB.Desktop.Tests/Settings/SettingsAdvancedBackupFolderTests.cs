using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using BookDB.Desktop.Settings;
using BookDB.Desktop.Startup;
using BookDB.Desktop.Tests.Helpers;
using BookDB.Logic.Library;
using BookDB.Logic.Lookups;
using Xunit;

namespace BookDB.Desktop.Tests.Settings;

public sealed class SettingsAdvancedBackupFolderTests
{
    private sealed class DictionarySettingsService : ISettingsService
    {
        public Dictionary<string, string?> Values { get; } = [];

        public Task<string?> GetAsync(string key, CancellationToken ct = default)
            => Task.FromResult(Values.GetValueOrDefault(key));

        public Task SetAsync(string key, string? value, CancellationToken ct = default)
        {
            Values[key] = value;
            return Task.CompletedTask;
        }
    }

    private static SettingsAdvancedTabViewModel CreateVm(ISettingsService settingsService)
        => new(
            settingsService,
            new TestLookupServiceFactory.NullFilePickerService(),
            new InMemoryBootstrapConfigService(),
            AppDataLocation.UserDefault(),
            supportsFileBackup: true);

    [Fact]
    public async Task LoadAsync_SeedsTheAutomaticFolderFromTheLegacyKey()
    {
        var ct = TestContext.Current.CancellationToken;
        var settings = new DictionarySettingsService();
        settings.Values[BackupFolderSettings.LegacyKey] = "old";
        var vm = CreateVm(settings);

        await vm.LoadAsync(ct);

        Assert.Equal("old", vm.AutoBackupFolder);
    }

    [Fact]
    public async Task SaveAsync_WritesOnlyTheAutomaticFolder()
    {
        var ct = TestContext.Current.CancellationToken;
        var settings = new DictionarySettingsService();
        settings.Values[BackupFolderSettings.LegacyKey] = "old";
        var vm = CreateVm(settings);
        await vm.LoadAsync(ct);
        vm.AutoBackupFolder = "new";

        await vm.SaveAsync(ct);

        Assert.Equal("new", settings.Values[BackupFolderSettings.AutomaticKey]);
        Assert.Equal("old", settings.Values[BackupFolderSettings.LegacyKey]);
        Assert.False(settings.Values.ContainsKey(BackupFolderSettings.ManualKey));
    }
}
