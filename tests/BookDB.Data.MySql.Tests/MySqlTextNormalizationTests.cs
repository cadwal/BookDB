using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using BookDB.Models.Configuration;
using BookDB.Models.Entities;
using BookDB.Models.Interfaces;
using BookDB.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using MySqlConnector;
using Xunit;

namespace BookDB.Data.MySql.Tests;

/// <summary>The text normalization pass's cases on MySQL and MariaDB, each in a database of its own in the shared container.</summary>
public abstract class MySqlTextNormalizationTests : TextNormalizationCases
{
    private readonly MySqlTestDbFixture _fixture;

    protected MySqlTextNormalizationTests(MySqlTestDbFixture fixture) => _fixture = fixture;

    protected override string? SkipReason => _fixture.IsAvailable ? null : _fixture.SkipReason;

    protected override bool UniqueIndexesTellCompositionApart => false;

    [Fact]
    public async Task ADecomposedNameEqualToAComposedOne_IsRefusedByTheUniqueIndex()
    {
        Assert.SkipUnless(_fixture.IsAvailable, _fixture.SkipReason);
        await using var db = await Factory.CreateDbContextAsync(Token);
        var composed = new Publisher { Name = "Fr" + ComposedA + "n Bok" };
        var other = new Publisher { Name = "placeholder" };
        db.Publishers.AddRange(composed, other);
        await db.SaveChangesAsync(Token);

        await Assert.ThrowsAsync<MySqlException>(() => db.Publishers.Where(p => p.PublisherId == other.PublisherId)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.Name, "Fr" + DecomposedA + "n Bok"), Token));
    }

    protected override async Task<ServiceProvider> CreateLibraryAsync(CancellationToken cancellationToken)
    {
        var name = "text_normalization_" + Guid.NewGuid().ToString("N");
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

        var services = new ServiceCollection();
        services.AddSingleton<IDataChangeTracker, DataChangeTracker>();
        services.AddSingleton(new AppSettings { Backend = DatabaseBackend.MySql });
        services.AddMySqlProvider(connectionString);
        return services.BuildServiceProvider();
    }
}

public sealed class MySqlServerTextNormalizationTests : MySqlTextNormalizationTests, IClassFixture<MySqlServerFixture>
{
    public MySqlServerTextNormalizationTests(MySqlServerFixture fixture) : base(fixture) { }
}

public sealed class MariaDbTextNormalizationTests : MySqlTextNormalizationTests, IClassFixture<MariaDbFixture>
{
    public MariaDbTextNormalizationTests(MariaDbFixture fixture) : base(fixture) { }
}
