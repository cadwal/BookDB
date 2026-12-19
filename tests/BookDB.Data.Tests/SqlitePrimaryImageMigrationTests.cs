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
/// The upgrade keeps one primary image per book where there were several: the front cover, then the lowest
/// DisplayOrder, then the lowest id; the rest stay as ordinary images.
/// </summary>
public sealed class SqlitePrimaryImageMigrationTests : IDisposable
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
    public async Task TheUpgrade_KeepsOnePrimaryPerBook_TheFrontCoverThenTheLowestOrderThenTheLowestId()
    {
        var connectionString = $"Data Source={_databasePath}";
        await RunAsync(connectionString, ShippedScripts(except: "V005_OnePrimaryImage"));
        Scalar(connectionString,
            "INSERT INTO Book (BookId, Title) VALUES (1, 'a'), (2, 'b'), (3, 'c');" +
            "INSERT INTO BookImage (BookImageId, BookId, ImageData, IsPrimary, DisplayOrder, BookImageTypeId) VALUES " +
            "(1, 1, X'00', 1, 0, 2), (2, 1, X'00', 1, 3, 0), (3, 1, X'00', 1, 1, 0), (4, 1, X'00', 0, 0, 0)," +
            "(5, 2, X'00', 1, 0, 0), (6, 2, X'00', 1, 0, 2), (7, 3, X'00', 1, 2, 0), (8, 3, X'00', 1, 2, 0);");

        await RunAsync(connectionString, ShippedScripts(except: null));

        Assert.Equal("3,5,7", Scalar(connectionString,
            "SELECT group_concat(BookImageId, ',') FROM (SELECT BookImageId FROM BookImage WHERE IsPrimary <> 0 ORDER BY BookImageId)"));
        Assert.Equal("8", Scalar(connectionString, "SELECT COUNT(*) FROM BookImage"));
    }
}
