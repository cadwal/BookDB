using System;
using System.Threading;
using System.Threading.Tasks;
using BookDB.Models.Configuration;
using BookDB.Models.Interfaces;
using BookDB.TestSupport;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using MySqlConnector;
using Xunit;

namespace BookDB.Data.MySql.Tests;

/// <summary>The library currency cases on MySQL and MariaDB, each in a database of its own in the shared container.</summary>
public abstract class MySqlLibraryCurrencyTests : LibraryCurrencyCases
{
    private readonly MySqlTestDbFixture _fixture;

    protected MySqlLibraryCurrencyTests(MySqlTestDbFixture fixture) => _fixture = fixture;

    protected override string? SkipReason => _fixture.IsAvailable ? null : _fixture.SkipReason;

    protected override async Task<ServiceProvider> CreateLibraryAsync(CancellationToken cancellationToken)
    {
        var name = "library_currencies_" + Guid.NewGuid().ToString("N");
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

public sealed class MySqlServerLibraryCurrencyTests : MySqlLibraryCurrencyTests, IClassFixture<MySqlServerFixture>
{
    public MySqlServerLibraryCurrencyTests(MySqlServerFixture fixture) : base(fixture) { }
}

public sealed class MariaDbLibraryCurrencyTests : MySqlLibraryCurrencyTests, IClassFixture<MariaDbFixture>
{
    public MariaDbLibraryCurrencyTests(MariaDbFixture fixture) : base(fixture) { }
}
