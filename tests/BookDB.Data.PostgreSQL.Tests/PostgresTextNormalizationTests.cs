using System;
using System.Threading;
using System.Threading.Tasks;
using BookDB.Models.Configuration;
using BookDB.Models.Interfaces;
using BookDB.TestSupport;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Xunit;

namespace BookDB.Data.PostgreSQL.Tests;

/// <summary>The text normalization pass's cases on PostgreSQL, each in a database of its own in the shared container.</summary>
public sealed class PostgresTextNormalizationTests : TextNormalizationCases, IClassFixture<PostgresTestDbFixture>
{
    private readonly PostgresTestDbFixture _fixture;

    public PostgresTextNormalizationTests(PostgresTestDbFixture fixture) => _fixture = fixture;

    protected override string? SkipReason => _fixture.IsAvailable ? null : _fixture.SkipReason;

    protected override async Task<ServiceProvider> CreateLibraryAsync(CancellationToken cancellationToken)
    {
        var name = "text_normalization_" + Guid.NewGuid().ToString("N");
        await using (var admin = new NpgsqlConnection(_fixture.ConnectionString))
        {
            await admin.OpenAsync(cancellationToken);
            await using var create = new NpgsqlCommand($"CREATE DATABASE {name}", admin);
            await create.ExecuteNonQueryAsync(cancellationToken);
        }

        var connectionString = new NpgsqlConnectionStringBuilder(_fixture.ConnectionString) { Database = name }.ToString();
        await new PostgresDbUpRunner(connectionString, NullLogger<DatabaseStartupService>.Instance)
            .RunAsync(new Progress<(int applied, int total)>(), cancellationToken);

        var services = new ServiceCollection();
        services.AddSingleton<IDataChangeTracker, DataChangeTracker>();
        services.AddSingleton(new AppSettings());
        services.AddPostgresProvider(connectionString);
        return services.BuildServiceProvider();
    }
}
