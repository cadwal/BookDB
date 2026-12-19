using System;
using System.Threading;
using System.Threading.Tasks;
using BookDB.Data.DbContexts;
using BookDB.Models.Interfaces;
using BookDB.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace BookDB.Data.PostgreSQL.Tests;

/// <summary>One primary image per book on PostgreSQL, in the shared container's database.</summary>
public sealed class PostgresOnePrimaryImageTests : OnePrimaryImageCases, IClassFixture<PostgresTestDbFixture>, IAsyncDisposable
{
    private readonly PostgresTestDbFixture _fixture;
    private ServiceProvider? _services;

    public PostgresOnePrimaryImageTests(PostgresTestDbFixture fixture) => _fixture = fixture;

    protected override string? SkipReason => _fixture.IsAvailable ? null : _fixture.SkipReason;

    protected override async Task<IDbContextFactory<BookDbContext>> CreateFactoryAsync(CancellationToken cancellationToken)
    {
        await new PostgresDbUpRunner(_fixture.ConnectionString, NullLogger<DatabaseStartupService>.Instance)
            .RunAsync(new Progress<(int applied, int total)>(), cancellationToken);
        var services = new ServiceCollection();
        services.AddSingleton<IDataChangeTracker, DataChangeTracker>();
        services.AddPostgresProvider(_fixture.ConnectionString);
        _services = services.BuildServiceProvider();
        return _services.GetRequiredService<IDbContextFactory<BookDbContext>>();
    }

    public async ValueTask DisposeAsync()
    {
        if (_services is not null)
            await _services.DisposeAsync();
    }
}
