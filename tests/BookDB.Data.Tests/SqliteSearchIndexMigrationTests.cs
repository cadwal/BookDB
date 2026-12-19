using System;
using System.Linq;
using System.Threading.Tasks;
using BookDB.Data.Interfaces;
using BookDB.Data.Sqlite;
using BookDB.Models.Interfaces;
using BookDB.TestSupport;
using DbUp.Engine;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace BookDB.Data.Tests;

/// <summary>
/// The upgrade that indexes people, series and publishers for quick search fills the indexes from the rows already
/// in the library, so a library upgraded to it finds its books by them at once.
/// </summary>
public sealed class SqliteSearchIndexMigrationTests : IDisposable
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
    public async Task TheUpgrade_IndexesThePeopleSeriesAndPublishersAlreadyInTheLibrary()
    {
        var connectionString = $"Data Source={_databasePath}";
        await RunAsync(connectionString, ShippedScripts(except: "V009_SearchPeopleSeriesPublishers"));
        Scalar(connectionString,
            "INSERT INTO Person (PersonId, DisplayName, SortName, BirthPlace) VALUES (100, 'Jan Berglin', 'Berglin, Jan', 'Göteborg');" +
            "INSERT INTO Series (SeriesId, Name) VALUES (100, 'Mumintrollen');" +
            "INSERT INTO Publisher (PublisherId, Name) VALUES (100, 'Piratförlaget');" +
            "INSERT INTO Book (BookId, Title, SeriesId, PublisherId) VALUES (1, 'a', NULL, NULL), (2, 'b', 100, NULL), (3, 'c', NULL, 100);" +
            "INSERT INTO BookContributor (BookId, PersonId, ContributorRoleId) VALUES (1, 100, (SELECT MIN(ContributorRoleId) FROM ContributorRole));");

        await RunAsync(connectionString, ShippedScripts(except: null));

        var services = new ServiceCollection();
        services.AddSingleton<IDataChangeTracker, DataChangeTracker>();
        services.AddSqliteProvider($"{connectionString};Pooling=False");
        await using var provider = services.BuildServiceProvider();
        var search = provider.GetRequiredService<IBookSearchProvider>();
        Assert.Equal([1], await search.SearchBookIdsAsync("jan berglin", TestContext.Current.CancellationToken));
        Assert.Equal([1], await search.SearchBookIdsAsync("göteborg", TestContext.Current.CancellationToken));
        Assert.Equal([2], await search.SearchBookIdsAsync("mumintrollen", TestContext.Current.CancellationToken));
        Assert.Equal([3], await search.SearchBookIdsAsync("piratförlaget", TestContext.Current.CancellationToken));
    }
}
