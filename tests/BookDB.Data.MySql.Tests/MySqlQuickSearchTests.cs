using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using BookDB.Data.DbContexts;
using BookDB.Data.Interfaces;
using BookDB.Data.Sqlite;
using BookDB.Logic.Library;
using BookDB.Models.Configuration;
using BookDB.Models.Entities;
using BookDB.Models.Interfaces;
using BookDB.Models.Results;
using BookDB.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using MySqlConnector;
using Xunit;

namespace BookDB.Data.MySql.Tests;

/// <summary>
/// Quick search's cases on MySQL and MariaDB, each in a database of its own in the shared container, and a SQLite
/// library moved into the server found by its author.
/// </summary>
public abstract class MySqlQuickSearchTests : QuickSearchCases
{
    private readonly MySqlTestDbFixture _fixture;
    private readonly string _sqlitePath = TestTemp.NewPath(".db");

    protected MySqlQuickSearchTests(MySqlTestDbFixture fixture) => _fixture = fixture;

    protected override string? SkipReason => _fixture.IsAvailable ? null : _fixture.SkipReason;

    private async Task<string> NewDatabaseAsync(CancellationToken cancellationToken)
    {
        var name = "quick_search_" + Guid.NewGuid().ToString("N");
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

        var connectionString = new MySqlConnectionStringBuilder(_fixture.ConnectionString) { Database = name, Pooling = false }
            .ConnectionString;
        await new MySqlDbUpRunner(connectionString, NullLogger<DatabaseStartupService>.Instance)
            .RunAsync(new Progress<(int applied, int total)>(), cancellationToken);
        return connectionString;
    }

    private static ServiceProvider BuildMySqlLibrary(string connectionString)
    {
        var services = new ServiceCollection();
        services.AddSingleton<IDataChangeTracker, DataChangeTracker>();
        services.AddSingleton(new AppSettings { Backend = DatabaseBackend.MySql });
        services.AddMySqlProvider(connectionString);
        return services.BuildServiceProvider();
    }

    protected override async Task<ServiceProvider> CreateLibraryAsync(CancellationToken cancellationToken) =>
        BuildMySqlLibrary(await NewDatabaseAsync(cancellationToken));

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        SqliteTestDatabase.Delete(_sqlitePath);
    }

    [Fact]
    public async Task ASqliteLibraryMovedIntoTheServer_FindsABookByItsAuthor()
    {
        Assert.SkipUnless(_fixture.IsAvailable, _fixture.SkipReason);
        var sqliteConnectionString = $"Data Source={_sqlitePath}";
        await new SqliteDbUpRunner(sqliteConnectionString, NullLogger<DatabaseStartupService>.Instance, TestTemp.NewPath(".upgrade-copies"))
            .RunAsync(new Progress<(int applied, int total)>(), Token);
        var sqliteServices = new ServiceCollection();
        sqliteServices.AddSingleton<IDataChangeTracker, DataChangeTracker>();
        sqliteServices.AddSqliteProvider($"{sqliteConnectionString};Pooling=False");
        await using var sqlite = sqliteServices.BuildServiceProvider();
        var sqliteFactory = sqlite.GetRequiredService<IDbContextFactory<BookDbContext>>();
        await using (var db = await sqliteFactory.CreateDbContextAsync(Token))
        {
            var roleId = await db.ContributorRoles.Where(role => role.Code == "Author").Select(role => role.ContributorRoleId).SingleAsync(Token);
            var person = new Person { DisplayName = "Jan Berglin", SortName = "Berglin, Jan" };
            var wanted = new Book { Title = "Morgonkaffe" };
            db.People.Add(person);
            db.Books.AddRange(wanted, new Book { Title = "Ondskan" });
            await db.SaveChangesAsync(Token);
            db.BookContributors.Add(new BookContributor { BookId = wanted.BookId, PersonId = person.PersonId, ContributorRoleId = roleId });
            await db.SaveChangesAsync(Token);
        }

        await using var server = BuildMySqlLibrary(await NewDatabaseAsync(Token));
        var moved = await new LibraryMigrationService().MigrateAsync(
            sqliteFactory, server.GetRequiredService<IDbContextFactory<BookDbContext>>(), new MySqlIdentitySequenceResync(),
            progress: null, Token);
        Assert.True(moved.Outcome == MigrationOutcome.Completed, $"failed at {moved.FailedTable}: {moved.ErrorMessage}");

        int expected;
        await using (var db = await server.GetRequiredService<IDbContextFactory<BookDbContext>>().CreateDbContextAsync(Token))
            expected = await db.Books.Where(b => b.Title == "Morgonkaffe").Select(b => b.BookId).SingleAsync(Token);
        Assert.Equal([expected], await server.GetRequiredService<IBookSearchProvider>().SearchBookIdsAsync("jan berglin", Token));
    }
}

public sealed class MySqlServerQuickSearchTests : MySqlQuickSearchTests, IClassFixture<MySqlServerFixture>
{
    public MySqlServerQuickSearchTests(MySqlServerFixture fixture) : base(fixture) { }
}

public sealed class MariaDbQuickSearchTests : MySqlQuickSearchTests, IClassFixture<MariaDbFixture>
{
    public MariaDbQuickSearchTests(MariaDbFixture fixture) : base(fixture) { }
}
