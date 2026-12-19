using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using BookDB.Data.Interfaces;
using BookDB.Models.Interfaces;
using BookDB.TestSupport;
using DbUp.Engine;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Xunit;

namespace BookDB.Data.PostgreSQL.Tests;

/// <summary>
/// Each script runs in its own transaction, so a script that fails partway changes nothing. Runs in a database of
/// its own, because the scripts here are test-only and would otherwise land in the shared journal.
/// </summary>
public sealed class PostgresUpgradeTests : IClassFixture<PostgresTestDbFixture>
{
    private static readonly SqlScript CreateProbe = new(
        "V900_CreateProbe.sql",
        "CREATE TABLE \"UpgradeProbe\" (\"Id\" integer PRIMARY KEY, \"Name\" text NOT NULL);" +
        "INSERT INTO \"UpgradeProbe\" VALUES (1, 'before');");

    private static readonly SqlScript RewriteThenFail = new(
        "V901_RewriteProbe.sql",
        "UPDATE \"UpgradeProbe\" SET \"Name\" = 'rewritten';" +
        "ALTER TABLE \"UpgradeProbe\" ADD COLUMN \"Extra\" integer;" +
        "INSERT INTO \"TableThatDoesNotExist\" VALUES (1);");

    private readonly PostgresTestDbFixture _fixture;

    public PostgresUpgradeTests(PostgresTestDbFixture fixture) => _fixture = fixture;

    private static Task RunAsync(string connectionString, params SqlScript[] scripts) =>
        new PostgresDbUpRunner(connectionString, NullLogger<DatabaseStartupService>.Instance, scripts)
            .RunAsync(new Progress<(int applied, int total)>(), TestContext.Current.CancellationToken);

    private async Task<string> NewDatabaseAsync(CancellationToken cancellationToken)
    {
        var name = "upgrade_" + Guid.NewGuid().ToString("N");
        await using (var admin = new NpgsqlConnection(_fixture.ConnectionString))
        {
            await admin.OpenAsync(cancellationToken);
            await using var create = new NpgsqlCommand($"CREATE DATABASE {name}", admin);
            await create.ExecuteNonQueryAsync(cancellationToken);
        }

        return new NpgsqlConnectionStringBuilder(_fixture.ConnectionString) { Database = name, Pooling = false }
            .ToString();
    }

    private static async Task<object?> ScalarAsync(string connectionString, string sql, CancellationToken cancellationToken)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(sql, connection);
        return await command.ExecuteScalarAsync(cancellationToken);
    }

    [Fact]
    public async Task AFailedScript_LeavesTheSchemaAndRowsAsTheyWere()
    {
        Assert.SkipUnless(_fixture.IsAvailable, _fixture.SkipReason);
        var cancellationToken = TestContext.Current.CancellationToken;
        var connectionString = await NewDatabaseAsync(cancellationToken);
        await RunAsync(connectionString, CreateProbe);

        var failure = await Assert.ThrowsAsync<DatabaseUpgradeFailedException>(
            () => RunAsync(connectionString, CreateProbe, RewriteThenFail));

        Assert.Equal(DatabaseUpgradeFailure.MigrationFailed, failure.Failure);
        Assert.Null(failure.PreUpgradeCopyPath);
        Assert.Equal("before", await ScalarAsync(connectionString, "SELECT \"Name\" FROM \"UpgradeProbe\"", cancellationToken));
        Assert.Equal(0L, await ScalarAsync(connectionString,
            "SELECT COUNT(*) FROM information_schema.columns WHERE table_name = 'UpgradeProbe' AND column_name = 'Extra'",
            cancellationToken));
        Assert.Equal(0L, await ScalarAsync(connectionString,
            "SELECT COUNT(*) FROM schemaversions WHERE scriptname = 'V901_RewriteProbe.sql'", cancellationToken));
    }

    [Fact]
    public async Task AFreshLibrary_IsStillBuiltByTheRealScripts()
    {
        Assert.SkipUnless(_fixture.IsAvailable, _fixture.SkipReason);
        var cancellationToken = TestContext.Current.CancellationToken;
        var connectionString = await NewDatabaseAsync(cancellationToken);

        await new PostgresDbUpRunner(connectionString, NullLogger<DatabaseStartupService>.Instance)
            .RunAsync(new Progress<(int applied, int total)>(), cancellationToken);

        Assert.True((bool)(await ScalarAsync(connectionString, "SELECT to_regclass('public.\"Book\"') IS NOT NULL", cancellationToken))!);
    }

    private static SqlScript[] ShippedScripts(string? except) =>
        typeof(PostgresDbUpRunner).Assembly.GetManifestResourceNames()
            .Where(name => name.EndsWith(".sql", StringComparison.Ordinal) && (except is null || !name.Contains(except, StringComparison.Ordinal)))
            .Order(StringComparer.Ordinal)
            .Select(name => SqlScript.FromStream(name, typeof(PostgresDbUpRunner).Assembly.GetManifestResourceStream(name)!))
            .ToArray();

    [Fact]
    public async Task TheUpgrade_KeepsOnePrimaryPerBook_TheFrontCoverThenTheLowestOrderThenTheLowestId()
    {
        Assert.SkipUnless(_fixture.IsAvailable, _fixture.SkipReason);
        var cancellationToken = TestContext.Current.CancellationToken;
        var connectionString = await NewDatabaseAsync(cancellationToken);
        await RunAsync(connectionString, ShippedScripts(except: "V003_OnePrimaryImage"));
        await ScalarAsync(connectionString,
            "INSERT INTO \"Book\" (\"BookId\", \"Title\") VALUES (1, 'a'), (2, 'b'), (3, 'c');" +
            "INSERT INTO \"BookImage\" (\"BookImageId\", \"BookId\", \"ImageData\", \"IsPrimary\", \"DisplayOrder\", \"BookImageTypeId\") VALUES " +
            "(1, 1, decode('00', 'hex'), true, 0, 2), (2, 1, decode('00', 'hex'), true, 3, 0), (3, 1, decode('00', 'hex'), true, 1, 0), (4, 1, decode('00', 'hex'), false, 0, 0), (5, 2, decode('00', 'hex'), true, 0, 0), (6, 2, decode('00', 'hex'), true, 0, 2), (7, 3, decode('00', 'hex'), true, 2, 0), (8, 3, decode('00', 'hex'), true, 2, 0);", cancellationToken);

        await RunAsync(connectionString, ShippedScripts(except: null));

        Assert.Equal("3,5,7", await ScalarAsync(connectionString,
            "SELECT string_agg(\"BookImageId\"::text, ',' ORDER BY \"BookImageId\") FROM \"BookImage\" WHERE \"IsPrimary\"",
            cancellationToken));
        Assert.Equal(8L, await ScalarAsync(connectionString, "SELECT COUNT(*) FROM \"BookImage\"", cancellationToken));
    }

    [Fact]
    public async Task TheUpgrade_RemovesEveryVolumeWithNoTitleAndNoRealChapter_AndKeepsTheRealOnesWhole()
    {
        Assert.SkipUnless(_fixture.IsAvailable, _fixture.SkipReason);
        var cancellationToken = TestContext.Current.CancellationToken;
        var connectionString = await NewDatabaseAsync(cancellationToken);
        await RunAsync(connectionString, ShippedScripts(except: "V006_RemoveEmptyVolumes"));
        await ScalarAsync(connectionString,
            EmptyVolumeUpgradeRows.Sql(name => $"\"{name}\"", trueLiteral: "true", falseLiteral: "false"), cancellationToken);

        await RunAsync(connectionString, ShippedScripts(except: null));

        Assert.Equal(EmptyVolumeUpgradeRows.RemainingVolumeIds, await ScalarAsync(connectionString,
            "SELECT string_agg(\"BookVolumeId\"::text, ',' ORDER BY \"BookVolumeId\") FROM \"BookVolume\"", cancellationToken));
        Assert.Equal(EmptyVolumeUpgradeRows.RemainingChapterIds, await ScalarAsync(connectionString,
            "SELECT string_agg(\"BookChapterId\"::text, ',' ORDER BY \"BookChapterId\") FROM \"BookChapter\"", cancellationToken));
        Assert.Equal(1L, await ScalarAsync(connectionString, "SELECT COUNT(*) FROM \"BookChapterContributor\"", cancellationToken));
        Assert.Equal(2L, await ScalarAsync(connectionString, "SELECT COUNT(*) FROM \"Book\"", cancellationToken));
    }

    [Fact]
    public async Task TheUpgrade_IndexesThePeopleSeriesAndPublishersAlreadyInTheLibrary()
    {
        Assert.SkipUnless(_fixture.IsAvailable, _fixture.SkipReason);
        var cancellationToken = TestContext.Current.CancellationToken;
        var connectionString = await NewDatabaseAsync(cancellationToken);
        await RunAsync(connectionString, ShippedScripts(except: "V007_SearchPeopleSeriesPublishers"));
        await ScalarAsync(connectionString,
            "INSERT INTO \"Person\" (\"PersonId\", \"DisplayName\", \"SortName\", \"BirthPlace\") VALUES (100, 'Jan Berglin', 'Berglin, Jan', 'Göteborg');" +
            "INSERT INTO \"Series\" (\"SeriesId\", \"Name\") VALUES (100, 'Mumintrollen');" +
            "INSERT INTO \"Publisher\" (\"PublisherId\", \"Name\") VALUES (100, 'Piratförlaget');" +
            "INSERT INTO \"Book\" (\"BookId\", \"Title\", \"SeriesId\", \"PublisherId\") VALUES (1, 'a', NULL, NULL), (2, 'b', 100, NULL), (3, 'c', NULL, 100);" +
            "INSERT INTO \"BookContributor\" (\"BookId\", \"PersonId\", \"ContributorRoleId\") VALUES (1, 100, (SELECT MIN(\"ContributorRoleId\") FROM \"ContributorRole\"));",
            cancellationToken);

        await RunAsync(connectionString, ShippedScripts(except: null));

        var services = new ServiceCollection();
        services.AddSingleton<IDataChangeTracker, DataChangeTracker>();
        services.AddPostgresProvider(connectionString);
        await using var provider = services.BuildServiceProvider();
        var search = provider.GetRequiredService<IBookSearchProvider>();
        Assert.Equal([1], await search.SearchBookIdsAsync("jan berglin", cancellationToken));
        Assert.Equal([1], await search.SearchBookIdsAsync("göteborg", cancellationToken));
        Assert.Equal([2], await search.SearchBookIdsAsync("mumintrollen", cancellationToken));
        Assert.Equal([3], await search.SearchBookIdsAsync("piratförlaget", cancellationToken));
    }

    [Fact]
    public async Task TheUpgrade_KeepsALexileNumberAsItsDigits()
    {
        Assert.SkipUnless(_fixture.IsAvailable, _fixture.SkipReason);
        var cancellationToken = TestContext.Current.CancellationToken;
        var connectionString = await NewDatabaseAsync(cancellationToken);
        await RunAsync(connectionString, ShippedScripts(except: "V009_LexileLevelAsText"));
        await ScalarAsync(connectionString,
            "INSERT INTO \"Book\" (\"BookId\", \"Title\", \"LexileLevel\") VALUES (1, 'Eragon', 890), (2, 'Rama', NULL);", cancellationToken);

        await RunAsync(connectionString, ShippedScripts(except: null));

        Assert.Equal("text", await ScalarAsync(connectionString,
            "SELECT data_type FROM information_schema.columns WHERE table_name = 'Book' AND column_name = 'LexileLevel'",
            cancellationToken));
        Assert.Equal("890", await ScalarAsync(connectionString, "SELECT \"LexileLevel\" FROM \"Book\" WHERE \"BookId\" = 1", cancellationToken));
        Assert.Equal(DBNull.Value, await ScalarAsync(connectionString, "SELECT \"LexileLevel\" FROM \"Book\" WHERE \"BookId\" = 2", cancellationToken));
    }
}
