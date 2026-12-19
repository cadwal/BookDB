using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using BookDB.Logic.Books;
using BookDB.Logic.Import;
using BookDB.Logic.Library;
using BookDB.TestSupport;
using Xunit;

namespace BookDB.Logic.Tests.Library;

public sealed class RestoreSettingsClassifierTests
{
    [Theory]
    // Machine-specific — kept on the live machine, never imported.
    [InlineData("WindowWidth", SettingsRestoreClass.SkipMachineSpecific)]
    [InlineData("WindowHeight", SettingsRestoreClass.SkipMachineSpecific)]
    [InlineData("WindowLeft", SettingsRestoreClass.SkipMachineSpecific)]
    [InlineData("WindowTop", SettingsRestoreClass.SkipMachineSpecific)]
    [InlineData("FilterPanelWidth", SettingsRestoreClass.SkipMachineSpecific)]
    [InlineData("DetailPanelWidth", SettingsRestoreClass.SkipMachineSpecific)]
    [InlineData("DetailPanelVisible", SettingsRestoreClass.SkipMachineSpecific)]
    [InlineData("ColumnVisible.Author", SettingsRestoreClass.SkipMachineSpecific)]
    [InlineData("BookList_ColumnState", SettingsRestoreClass.SkipMachineSpecific)]
    [InlineData("BookList_SortState", SettingsRestoreClass.SkipMachineSpecific)]
    [InlineData("BookList_ThumbnailVisible", SettingsRestoreClass.SkipMachineSpecific)]
    [InlineData("LastBackupFolder", SettingsRestoreClass.SkipMachineSpecific)]
    [InlineData("BackupFolder.Manual", SettingsRestoreClass.SkipMachineSpecific)]
    [InlineData("BackupFolder.Automatic", SettingsRestoreClass.SkipMachineSpecific)]
    [InlineData("Import.ReaderwareToolPath", SettingsRestoreClass.SkipMachineSpecific)]
    [InlineData("ReleaseNotes.LastSeenVersion", SettingsRestoreClass.SkipMachineSpecific)]
    // User preferences — carried across the restore.
    [InlineData("AutoBackup.Enabled", SettingsRestoreClass.Apply)]
    [InlineData("AutoBackup.Format", SettingsRestoreClass.Apply)]
    [InlineData("DefaultCollectionId", SettingsRestoreClass.Apply)]
    [InlineData("LastSelectedCollectionIds", SettingsRestoreClass.Apply)]
    [InlineData("Import.OverwritePolicy", SettingsRestoreClass.Apply)]
    [InlineData("LookupEnabled.GoogleBooks", SettingsRestoreClass.Apply)]
    [InlineData("PrintPresets", SettingsRestoreClass.Apply)]
    [InlineData("AuthorFacetLabel", SettingsRestoreClass.Apply)]
    [InlineData("Library.DefaultCurrency", SettingsRestoreClass.Apply)]
    public void Classify_MatchesExpected(string key, SettingsRestoreClass expected)
        => Assert.Equal(expected, RestoreSettingsClassifier.Classify(key));

    [Fact]
    public void Classify_UnknownKey_IsUnknown()
        => Assert.Equal(SettingsRestoreClass.Unknown, RestoreSettingsClassifier.Classify("SomethingBrandNew"));

    /// <summary>
    /// Completeness guard: every Settings key the source writes via the settings service must be classified.
    /// A new SetAsync/GetAsync key that nobody categorised fails the build here, forcing a conscious choice. A key
    /// given as a constant is read from the constant's declaration; a name with none fails too, unless it is
    /// <c>key</c>, the parameter of a method that only passes a key on.
    /// </summary>
    [Fact]
    public void EverySettingsKeyInSource_IsClassified()
    {
        var srcDir = Path.Combine(RepoRoot.Path, "src");
        var literalKey = new Regex(@"\b(?:Set|Get|LoadDoubleSetting)Async\(\s*""([^""]+)""");
        var namedKey = new Regex(@"settings(?:Service)?\.(?:Set|Get)Async\(\s*(?:(\w+)\.)?(\w+)\s*[,)]", RegexOptions.IgnoreCase);
        var constant = new Regex(@"\bconst string (\w+)\s*=\s*""([^""]*)""");
        var classDeclaration = new Regex(@"\bclass (\w+)");

        var sources = SourceFiles.Under(srcDir, "*.cs")
            .Select(File.ReadAllText)
            .ToList();
        string ClassAround(string source, int index) =>
            classDeclaration.Matches(source[..index]).LastOrDefault()?.Groups[1].Value ?? string.Empty;
        var constants = sources
            .SelectMany(source => constant.Matches(source).Select(match =>
                (Class: ClassAround(source, match.Index), Name: match.Groups[1].Value, Value: match.Groups[2].Value)))
            .ToLookup(found => (found.Class, found.Name), found => found.Value);

        var keys = sources.SelectMany(source => literalKey.Matches(source).Select(match => match.Groups[1].Value)).ToHashSet();
        var unresolved = new List<string>();
        foreach (var source in sources)
        {
            foreach (Match match in namedKey.Matches(source))
            {
                var name = match.Groups[2].Value;
                if (name == "key")
                    continue;
                var owner = match.Groups[1].Success ? match.Groups[1].Value : ClassAround(source, match.Index);
                var values = constants[(owner, name)].ToList();
                if (values.Count == 0)
                    unresolved.Add($"{owner}.{name}");
                keys.UnionWith(values);
            }
        }

        // The scan must find each way a key is given, or the guard is vacuous.
        Assert.Contains("PrintPresets", keys);
        Assert.Contains(DefaultCurrencyService.SettingKey, keys);
        Assert.Contains(ImportPolicies.SettingKey, keys);
        Assert.Empty(unresolved);

        var unclassified = keys.Where(k => RestoreSettingsClassifier.Classify(k) == SettingsRestoreClass.Unknown).ToList();
        Assert.True(unclassified.Count == 0,
            "Unclassified Settings keys (add to RestoreSettingsClassifier as Apply or SkipMachineSpecific): "
            + string.Join(", ", unclassified));
    }
}
