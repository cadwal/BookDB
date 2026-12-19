using System;
using System.Linq;
using System.Threading.Tasks;
using BookDB.Data.Sqlite;
using BookDB.TestSupport;
using DbUp.Engine;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace BookDB.Data.Tests;

/// <summary>
/// The upgrade removes Readerware's empty default volumes with their chapters. A volume with a title, or with a
/// chapter that carries anything, stays with all its chapters, the empty ones too.
/// </summary>
public sealed class SqliteEmptyVolumeMigrationTests : IDisposable
{
    private readonly string _databasePath = TestTemp.NewPath(".db");
    private readonly string _copyFolder = TestTemp.NewPath(".upgrade-copies");

    public void Dispose()
    {
        SqliteTestDatabase.Delete(_databasePath);
        if (System.IO.Directory.Exists(_copyFolder))
            foreach (var copy in System.IO.Directory.GetFiles(_copyFolder))
                SqliteTestDatabase.Delete(copy);
    }

    private static SqlScript[] ShippedScripts(string? except) =>
        typeof(SqliteDbUpRunner).Assembly.GetManifestResourceNames()
            .Where(name => name.EndsWith(".sql", StringComparison.Ordinal) && (except is null || !name.Contains(except, StringComparison.Ordinal)))
            .Order(StringComparer.Ordinal)
            .Select(name => SqlScript.FromStream(name, typeof(SqliteDbUpRunner).Assembly.GetManifestResourceStream(name)!))
            .ToArray();

    private Task RunAsync(string connectionString, SqlScript[] scripts) =>
        new SqliteDbUpRunner(connectionString, NullLogger<DatabaseStartupService>.Instance, _copyFolder, scripts)
            .RunAsync(new Progress<(int applied, int total)>(), TestContext.Current.CancellationToken);

    private static string? Scalar(string connectionString, string sql)
    {
        using var connection = new SqliteConnection($"{connectionString};Pooling=False");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return command.ExecuteScalar()?.ToString();
    }

    [Fact]
    public async Task TheUpgrade_RemovesEveryVolumeWithNoTitleAndNoRealChapter_AndKeepsTheRealOnesWhole()
    {
        var connectionString = $"Data Source={_databasePath}";
        await RunAsync(connectionString, ShippedScripts(except: "V008_RemoveEmptyVolumes"));
        Scalar(connectionString, EmptyVolumeUpgradeRows.Sql(name => name, trueLiteral: "1", falseLiteral: "0"));

        await RunAsync(connectionString, ShippedScripts(except: null));

        Assert.Equal(EmptyVolumeUpgradeRows.RemainingVolumeIds, Scalar(connectionString,
            "SELECT group_concat(BookVolumeId, ',') FROM (SELECT BookVolumeId FROM BookVolume ORDER BY BookVolumeId)"));
        Assert.Equal(EmptyVolumeUpgradeRows.RemainingChapterIds, Scalar(connectionString,
            "SELECT group_concat(BookChapterId, ',') FROM (SELECT BookChapterId FROM BookChapter ORDER BY BookChapterId)"));
        Assert.Equal("1", Scalar(connectionString, "SELECT COUNT(*) FROM BookChapterContributor"));
        Assert.Equal("2", Scalar(connectionString, "SELECT COUNT(*) FROM Book"));
    }
}
