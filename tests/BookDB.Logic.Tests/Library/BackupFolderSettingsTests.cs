using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using BookDB.Logic.Library;
using BookDB.Logic.Lookups;
using BookDB.TestSupport;
using Xunit;

namespace BookDB.Logic.Tests.Library;

public sealed class BackupFolderSettingsTests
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

    [Fact]
    public async Task BothFolders_SeedFromTheLegacyKeyWhenTheyHaveNoValueOfTheirOwn()
    {
        var ct = TestContext.Current.CancellationToken;
        var settings = new DictionarySettingsService();
        settings.Values[BackupFolderSettings.LegacyKey] = "old";

        Assert.Equal("old", await BackupFolderSettings.GetManualAsync(settings, ct));
        Assert.Equal("old", await BackupFolderSettings.GetAutomaticAsync(settings, ct));
    }

    [Fact]
    public async Task AFolderWithItsOwnValue_IgnoresTheLegacyKeyAndTheOtherFolder()
    {
        var ct = TestContext.Current.CancellationToken;
        var settings = new DictionarySettingsService();
        settings.Values[BackupFolderSettings.LegacyKey] = "old";
        settings.Values[BackupFolderSettings.ManualKey] = "manual";

        Assert.Equal("manual", await BackupFolderSettings.GetManualAsync(settings, ct));
        Assert.Equal("old", await BackupFolderSettings.GetAutomaticAsync(settings, ct));
    }

    [Fact]
    public async Task NoValueAnywhere_IsNull()
    {
        var ct = TestContext.Current.CancellationToken;
        var settings = new DictionarySettingsService();

        Assert.Null(await BackupFolderSettings.GetManualAsync(settings, ct));
        Assert.Null(await BackupFolderSettings.GetAutomaticAsync(settings, ct));
    }

    [Fact]
    public void NothingInSource_WritesTheLegacyKey()
    {
        var writes = new Regex(@"SetAsync\(\s*(""LastBackupFolder""|BackupFolderSettings\.LegacyKey)", RegexOptions.Compiled);
        var offenders = SourceFiles.Under(Path.Combine(RepoRoot.Path, "src"), "*.cs")
            .Where(file => writes.IsMatch(File.ReadAllText(file)))
            .ToList();

        Assert.Empty(offenders);
    }
}
