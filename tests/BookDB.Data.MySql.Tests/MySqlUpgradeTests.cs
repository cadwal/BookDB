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
using MySqlConnector;
using Xunit;

namespace BookDB.Data.MySql.Tests;

/// <summary>
/// MySQL and MariaDB commit DDL on their own, so neither a transaction nor a copy covers a script that fails
/// partway. The rule for a script is that it can be run again from the top: DbUp records it only once it
/// succeeds and runs it again at the next start. Runs in a database of its own, because the scripts here are
/// test-only and would otherwise land in the shared journal.
/// </summary>
public abstract class MySqlUpgradeTests
{
    private const string ScriptName = "V900_RewriteProbe.sql";

    // The same script as it stood when it failed and as it was fixed: DbUp matches by name.
    private static readonly SqlScript FailsPartway = new(
        ScriptName,
        "CREATE TABLE IF NOT EXISTS UpgradeProbe (Id INT PRIMARY KEY, Name VARCHAR(20) NOT NULL);" +
        "INSERT IGNORE INTO UpgradeProbe (Id, Name) VALUES (1, 'created');" +
        "INSERT INTO TableThatDoesNotExist (Id) VALUES (1);");

    private static readonly SqlScript Completes = new(
        ScriptName,
        "CREATE TABLE IF NOT EXISTS UpgradeProbe (Id INT PRIMARY KEY, Name VARCHAR(20) NOT NULL);" +
        "INSERT IGNORE INTO UpgradeProbe (Id, Name) VALUES (1, 'created');" +
        "UPDATE UpgradeProbe SET Name = 'rewritten' WHERE Id = 1;");

    private readonly MySqlTestDbFixture _fixture;

    protected MySqlUpgradeTests(MySqlTestDbFixture fixture) => _fixture = fixture;

    private static Task RunAsync(string connectionString, params SqlScript[] scripts) =>
        new MySqlDbUpRunner(connectionString, NullLogger<DatabaseStartupService>.Instance, scripts)
            .RunAsync(new Progress<(int applied, int total)>(), TestContext.Current.CancellationToken);

    private async Task<string> NewDatabaseAsync(CancellationToken cancellationToken)
    {
        var name = "upgrade_" + Guid.NewGuid().ToString("N");
        // The container's own account may not create databases; its root account has the same password.
        var rootConnectionString = new MySqlConnectionStringBuilder(_fixture.ConnectionString) { UserID = "root" }.ConnectionString;
        await using (var admin = new MySqlConnection(rootConnectionString))
        {
            await admin.OpenAsync(cancellationToken);
            var user = new MySqlConnectionStringBuilder(_fixture.ConnectionString).UserID;
            await using var create = new MySqlCommand(
                $"CREATE DATABASE `{name}`; GRANT ALL ON `{name}`.* TO '{user}'@'%'", admin);
            await create.ExecuteNonQueryAsync(cancellationToken);
        }

        return new MySqlConnectionStringBuilder(_fixture.ConnectionString) { Database = name, Pooling = false }
            .ConnectionString;
    }

    private static async Task<object?> ScalarAsync(string connectionString, string sql, CancellationToken cancellationToken)
    {
        await using var connection = new MySqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new MySqlCommand(sql, connection);
        return await command.ExecuteScalarAsync(cancellationToken);
    }

    [Fact]
    public async Task AScriptThatFailedPartway_CompletesAtTheNextStart()
    {
        Assert.SkipUnless(_fixture.IsAvailable, _fixture.SkipReason);
        var cancellationToken = TestContext.Current.CancellationToken;
        var connectionString = await NewDatabaseAsync(cancellationToken);

        var failure = await Assert.ThrowsAsync<DatabaseUpgradeFailedException>(
            () => RunAsync(connectionString, FailsPartway));
        Assert.Equal(DatabaseUpgradeFailure.MigrationFailed, failure.Failure);
        Assert.Equal("created", await ScalarAsync(connectionString, "SELECT Name FROM UpgradeProbe", cancellationToken));

        await RunAsync(connectionString, Completes);

        Assert.Equal("rewritten", await ScalarAsync(connectionString, "SELECT Name FROM UpgradeProbe", cancellationToken));
        Assert.Equal(1L, Convert.ToInt64(await ScalarAsync(connectionString, "SELECT COUNT(*) FROM UpgradeProbe", cancellationToken)));
    }

    [Fact]
    public async Task AFreshLibrary_IsStillBuiltByTheRealScripts()
    {
        Assert.SkipUnless(_fixture.IsAvailable, _fixture.SkipReason);
        var cancellationToken = TestContext.Current.CancellationToken;
        var connectionString = await NewDatabaseAsync(cancellationToken);

        await new MySqlDbUpRunner(connectionString, NullLogger<DatabaseStartupService>.Instance)
            .RunAsync(new Progress<(int applied, int total)>(), cancellationToken);

        Assert.Equal(1L, Convert.ToInt64(await ScalarAsync(connectionString,
            "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema = DATABASE() AND table_name = 'Book'",
            cancellationToken)));
    }

    private static SqlScript[] ShippedScripts(string? except) =>
        typeof(MySqlDbUpRunner).Assembly.GetManifestResourceNames()
            .Where(name => name.EndsWith(".sql", StringComparison.Ordinal) && (except is null || !name.Contains(except, StringComparison.Ordinal)))
            .Order(StringComparer.Ordinal)
            .Select(name => SqlScript.FromStream(name, typeof(MySqlDbUpRunner).Assembly.GetManifestResourceStream(name)!))
            .ToArray();

    [Fact]
    public async Task TheUpgrade_KeepsOnePrimaryPerBook_TheFrontCoverThenTheLowestOrderThenTheLowestId()
    {
        Assert.SkipUnless(_fixture.IsAvailable, _fixture.SkipReason);
        var cancellationToken = TestContext.Current.CancellationToken;
        var connectionString = await NewDatabaseAsync(cancellationToken);
        await RunAsync(connectionString, ShippedScripts(except: "V004_OnePrimaryImage"));
        await ScalarAsync(connectionString,
            "INSERT INTO `Book` (`BookId`, `Title`) VALUES (1, 'a'), (2, 'b'), (3, 'c');" +
            "INSERT INTO `BookImage` (`BookImageId`, `BookId`, `ImageData`, `IsPrimary`, `DisplayOrder`, `BookImageTypeId`) VALUES " +
            "(1, 1, X'00', 1, 0, 2), (2, 1, X'00', 1, 3, 0), (3, 1, X'00', 1, 1, 0), (4, 1, X'00', 0, 0, 0)," +
            "(5, 2, X'00', 1, 0, 0), (6, 2, X'00', 1, 0, 2), (7, 3, X'00', 1, 2, 0), (8, 3, X'00', 1, 2, 0);",
            cancellationToken);

        await RunAsync(connectionString, ShippedScripts(except: null));

        Assert.Equal("3,5,7", Convert.ToString(await ScalarAsync(connectionString,
            "SELECT GROUP_CONCAT(`BookImageId` ORDER BY `BookImageId`) FROM `BookImage` WHERE `IsPrimary` <> 0",
            cancellationToken)));
        Assert.Equal(8L, Convert.ToInt64(await ScalarAsync(connectionString, "SELECT COUNT(*) FROM `BookImage`", cancellationToken)));
    }

    [Fact]
    public async Task TheUpgrade_RemovesEveryVolumeWithNoTitleAndNoRealChapter_AndKeepsTheRealOnesWhole()
    {
        Assert.SkipUnless(_fixture.IsAvailable, _fixture.SkipReason);
        var cancellationToken = TestContext.Current.CancellationToken;
        var connectionString = await NewDatabaseAsync(cancellationToken);
        await RunAsync(connectionString, ShippedScripts(except: "V008_RemoveEmptyVolumes"));
        await ScalarAsync(connectionString,
            EmptyVolumeUpgradeRows.Sql(name => $"`{name}`", trueLiteral: "1", falseLiteral: "0"), cancellationToken);

        await RunAsync(connectionString, ShippedScripts(except: null));

        Assert.Equal(EmptyVolumeUpgradeRows.RemainingVolumeIds, Convert.ToString(await ScalarAsync(connectionString,
            "SELECT GROUP_CONCAT(`BookVolumeId` ORDER BY `BookVolumeId`) FROM `BookVolume`", cancellationToken)));
        Assert.Equal(EmptyVolumeUpgradeRows.RemainingChapterIds, Convert.ToString(await ScalarAsync(connectionString,
            "SELECT GROUP_CONCAT(`BookChapterId` ORDER BY `BookChapterId`) FROM `BookChapter`", cancellationToken)));
        Assert.Equal(1L, Convert.ToInt64(await ScalarAsync(connectionString, "SELECT COUNT(*) FROM `BookChapterContributor`", cancellationToken)));
        Assert.Equal(2L, Convert.ToInt64(await ScalarAsync(connectionString, "SELECT COUNT(*) FROM `Book`", cancellationToken)));
    }

    [Fact]
    public async Task TheUpgrade_IndexesThePeopleSeriesAndPublishersAlreadyInTheLibrary()
    {
        Assert.SkipUnless(_fixture.IsAvailable, _fixture.SkipReason);
        var cancellationToken = TestContext.Current.CancellationToken;
        var connectionString = await NewDatabaseAsync(cancellationToken);
        // The three scripts that add the people's, series' and publishers' keys are the only ones named "_Search".
        await RunAsync(connectionString, ShippedScripts(except: "_Search"));
        await ScalarAsync(connectionString,
            "INSERT INTO `Person` (`PersonId`, `DisplayName`, `SortName`, `BirthPlace`) VALUES (100, 'Jan Berglin', 'Berglin, Jan', 'Göteborg');" +
            "INSERT INTO `Series` (`SeriesId`, `Name`) VALUES (100, 'Mumintrollen');" +
            "INSERT INTO `Publisher` (`PublisherId`, `Name`) VALUES (100, 'Piratförlaget');" +
            "INSERT INTO `Book` (`BookId`, `Title`, `SeriesId`, `PublisherId`) VALUES (1, 'a', NULL, NULL), (2, 'b', 100, NULL), (3, 'c', NULL, 100);" +
            "INSERT INTO `BookContributor` (`BookId`, `PersonId`, `ContributorRoleId`) VALUES (1, 100, (SELECT MIN(`ContributorRoleId`) FROM `ContributorRole`));",
            cancellationToken);

        await RunAsync(connectionString, ShippedScripts(except: null));

        var services = new ServiceCollection();
        services.AddSingleton<IDataChangeTracker, DataChangeTracker>();
        services.AddMySqlProvider(connectionString);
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
        await RunAsync(connectionString, ShippedScripts(except: "V013_LexileLevelAsText"));
        await ScalarAsync(connectionString,
            "INSERT INTO `Book` (`BookId`, `Title`, `LexileLevel`) VALUES (1, 'Eragon', 890), (2, 'Rama', NULL);", cancellationToken);

        await RunAsync(connectionString, ShippedScripts(except: null));

        Assert.Equal("varchar", await ScalarAsync(connectionString,
            "SELECT DATA_TYPE FROM information_schema.columns WHERE table_schema = DATABASE() AND table_name = 'Book' AND column_name = 'LexileLevel'",
            cancellationToken));
        Assert.Equal("890", await ScalarAsync(connectionString, "SELECT `LexileLevel` FROM `Book` WHERE `BookId` = 1", cancellationToken));
        Assert.Equal(DBNull.Value, await ScalarAsync(connectionString, "SELECT `LexileLevel` FROM `Book` WHERE `BookId` = 2", cancellationToken));
        await ScalarAsync(connectionString, "UPDATE `Book` SET `LexileLevel` = 'AD590L' WHERE `BookId` = 1", cancellationToken);
        Assert.Equal("AD590L", await ScalarAsync(connectionString, "SELECT `LexileLevel` FROM `Book` WHERE `BookId` = 1", cancellationToken));
    }

    [Fact]
    public async Task TheUpgrade_KeepsEveryAmount_AndTakesMoreDecimals()
    {
        Assert.SkipUnless(_fixture.IsAvailable, _fixture.SkipReason);
        var cancellationToken = TestContext.Current.CancellationToken;
        var connectionString = await NewDatabaseAsync(cancellationToken);
        await RunAsync(connectionString, ShippedScripts(except: "V015_AmountsKeepTheirDecimals"));
        await ScalarAsync(connectionString,
            "INSERT INTO `Book` (`BookId`, `Title`, `PurchasePrice`, `Weight`) VALUES (1, 'Priced', 9999999999999999.99, 1.234), (2, 'Unpriced', NULL, NULL);",
            cancellationToken);

        await RunAsync(connectionString, ShippedScripts(except: null));

        Assert.Equal(1L, await ScalarAsync(connectionString,
            "SELECT COUNT(*) FROM `Book` WHERE `BookId` = 1 AND `PurchasePrice` = 9999999999999999.99 AND `Weight` = 1.234", cancellationToken));
        Assert.Equal(DBNull.Value, await ScalarAsync(connectionString, "SELECT `PurchasePrice` FROM `Book` WHERE `BookId` = 2", cancellationToken));
        await ScalarAsync(connectionString, "UPDATE `Book` SET `SalePrice` = 12.555 WHERE `BookId` = 2", cancellationToken);
        Assert.Equal(1L, await ScalarAsync(connectionString, "SELECT COUNT(*) FROM `Book` WHERE `SalePrice` = 12.555", cancellationToken));
    }
}

public sealed class MySqlServerUpgradeTests : MySqlUpgradeTests, IClassFixture<MySqlServerFixture>
{
    public MySqlServerUpgradeTests(MySqlServerFixture fixture) : base(fixture) { }
}

public sealed class MariaDbUpgradeTests : MySqlUpgradeTests, IClassFixture<MariaDbFixture>
{
    public MariaDbUpgradeTests(MariaDbFixture fixture) : base(fixture) { }
}
