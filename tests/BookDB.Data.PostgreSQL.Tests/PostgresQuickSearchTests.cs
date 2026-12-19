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
using Npgsql;
using Xunit;

namespace BookDB.Data.PostgreSQL.Tests;

/// <summary>
/// Quick search's cases on PostgreSQL, each in a database of its own in the shared container, and a SQLite library
/// moved into PostgreSQL found by its author.
/// </summary>
public sealed class PostgresQuickSearchTests : QuickSearchCases, IClassFixture<PostgresTestDbFixture>
{
    private readonly PostgresTestDbFixture _fixture;
    private readonly string _sqlitePath = TestTemp.NewPath(".db");

    public PostgresQuickSearchTests(PostgresTestDbFixture fixture) => _fixture = fixture;

    protected override string? SkipReason => _fixture.IsAvailable ? null : _fixture.SkipReason;

    private async Task<string> NewDatabaseAsync(CancellationToken cancellationToken)
    {
        var name = "quick_search_" + Guid.NewGuid().ToString("N");
        await using (var admin = new NpgsqlConnection(_fixture.ConnectionString))
        {
            await admin.OpenAsync(cancellationToken);
            await using var create = new NpgsqlCommand($"CREATE DATABASE {name}", admin);
            await create.ExecuteNonQueryAsync(cancellationToken);
        }

        var connectionString = new NpgsqlConnectionStringBuilder(_fixture.ConnectionString) { Database = name }.ToString();
        await new PostgresDbUpRunner(connectionString, NullLogger<DatabaseStartupService>.Instance)
            .RunAsync(new Progress<(int applied, int total)>(), cancellationToken);
        return connectionString;
    }

    private static ServiceProvider BuildPostgresLibrary(string connectionString)
    {
        var services = new ServiceCollection();
        services.AddSingleton<IDataChangeTracker, DataChangeTracker>();
        services.AddSingleton(new AppSettings());
        services.AddPostgresProvider(connectionString);
        return services.BuildServiceProvider();
    }

    protected override async Task<ServiceProvider> CreateLibraryAsync(CancellationToken cancellationToken) =>
        BuildPostgresLibrary(await NewDatabaseAsync(cancellationToken));

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        SqliteTestDatabase.Delete(_sqlitePath);
    }

    [Fact]
    public async Task ASqliteLibraryMovedIntoPostgres_FindsABookByItsAuthor()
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

        await using var postgres = BuildPostgresLibrary(await NewDatabaseAsync(Token));
        var moved = await new LibraryMigrationService().MigrateAsync(
            sqliteFactory, postgres.GetRequiredService<IDbContextFactory<BookDbContext>>(), new PostgresIdentitySequenceResync(),
            progress: null, Token);
        Assert.True(moved.Outcome == MigrationOutcome.Completed, $"failed at {moved.FailedTable}: {moved.ErrorMessage}");

        int expected;
        await using (var db = await postgres.GetRequiredService<IDbContextFactory<BookDbContext>>().CreateDbContextAsync(Token))
            expected = await db.Books.Where(b => b.Title == "Morgonkaffe").Select(b => b.BookId).SingleAsync(Token);
        Assert.Equal([expected], await postgres.GetRequiredService<IBookSearchProvider>().SearchBookIdsAsync("jan berglin", Token));
    }
}
