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

namespace BookDB.Data.MySql.Tests;

/// <summary>*Add a copy*'s write on MySQL and MariaDB, in each shared container's database.</summary>
public abstract class MySqlAddCopyTests : AddCopyCases, IAsyncDisposable
{
    private readonly MySqlTestDbFixture _fixture;
    private ServiceProvider? _services;

    protected MySqlAddCopyTests(MySqlTestDbFixture fixture) => _fixture = fixture;

    protected override string? SkipReason => _fixture.IsAvailable ? null : _fixture.SkipReason;

    protected override async Task<IDbContextFactory<BookDbContext>> CreateFactoryAsync(CancellationToken cancellationToken)
    {
        await new MySqlDbUpRunner(_fixture.ConnectionString, NullLogger<DatabaseStartupService>.Instance)
            .RunAsync(new Progress<(int applied, int total)>(), cancellationToken);
        var services = new ServiceCollection();
        services.AddSingleton<IDataChangeTracker, DataChangeTracker>();
        services.AddMySqlProvider(_fixture.ConnectionString);
        _services = services.BuildServiceProvider();
        return _services.GetRequiredService<IDbContextFactory<BookDbContext>>();
    }

    public async ValueTask DisposeAsync()
    {
        if (_services is not null)
            await _services.DisposeAsync();
    }
}

public sealed class MySqlServerAddCopyTests : MySqlAddCopyTests, IClassFixture<MySqlServerFixture>
{
    public MySqlServerAddCopyTests(MySqlServerFixture fixture) : base(fixture) { }
}

public sealed class MariaDbAddCopyTests : MySqlAddCopyTests, IClassFixture<MariaDbFixture>
{
    public MariaDbAddCopyTests(MariaDbFixture fixture) : base(fixture) { }
}
