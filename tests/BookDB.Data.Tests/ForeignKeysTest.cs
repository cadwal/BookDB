using System.Threading.Tasks;
using BookDB.Data.DbContexts;
using BookDB.Data.Sqlite;
using BookDB.Models.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BookDB.Data.Tests;

/// <summary>
/// SQLite enforces foreign keys per connection. Two things turn it on today, the bundled native library's
/// default and <c>SqlitePragmaInterceptor</c>, so removing either alone leaves this green; the test holds
/// the outcome, read through <c>AddSqliteProvider</c> rather than a fixture that adds the interceptor itself.
/// </summary>
public sealed class ForeignKeysTest(SqliteTestDbFixture fixture) : IClassFixture<SqliteTestDbFixture>
{
    private readonly SqliteTestDbFixture _fixture = fixture;

    [Fact]
    public async Task ForeignKeysAreEnforcedOnTheApplicationsConnections()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IDataChangeTracker, DataChangeTracker>()
            .AddSqliteProvider(_fixture.ConnectionString);
        await using var serviceProvider = services.BuildServiceProvider();
        var factory = serviceProvider.GetRequiredService<IDbContextFactory<BookDbContext>>();

        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        await db.Database.OpenConnectionAsync(cancellationToken);
        await using var command = db.Database.GetDbConnection().CreateCommand();
        command.CommandText = "PRAGMA foreign_keys";

        var result = await command.ExecuteScalarAsync(cancellationToken);

        Assert.Equal(1L, result);
    }
}
