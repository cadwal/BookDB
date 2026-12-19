using System;
using System.Threading;
using System.Threading.Tasks;
using BookDB.Data;
using BookDB.Data.DbContexts;
using BookDB.Data.Sqlite;
using BookDB.Models.Configuration;
using BookDB.Models.Interfaces;
using BookDB.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace BookDB.Logic.Tests.Books;

/// <summary>One primary image per book on SQLite, each case in a library file of its own.</summary>
public sealed class SqliteOnePrimaryImageTests : OnePrimaryImageCases, IAsyncDisposable
{
    private readonly string _databasePath = TestTemp.NewPath(".db");
    private ServiceProvider? _services;

    protected override async Task<IDbContextFactory<BookDbContext>> CreateFactoryAsync(CancellationToken cancellationToken)
    {
        var connectionString = $"Data Source={_databasePath}";
        await new SqliteDbUpRunner(connectionString, NullLogger<DatabaseStartupService>.Instance, TestTemp.NewPath(".upgrade-copies"))
            .RunAsync(new Progress<(int applied, int total)>(), cancellationToken);
        var services = new ServiceCollection();
        services.AddSingleton<IDataChangeTracker, DataChangeTracker>();
        services.AddSingleton(new AppSettings { SqliteLibraryPath = _databasePath });
        services.AddSqliteProvider(connectionString);
        _services = services.BuildServiceProvider();
        return _services.GetRequiredService<IDbContextFactory<BookDbContext>>();
    }

    public async ValueTask DisposeAsync()
    {
        if (_services is not null)
            await _services.DisposeAsync();
        SqliteTestDatabase.Delete(_databasePath);
    }
}
