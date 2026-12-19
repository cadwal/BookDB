using System;
using System.Threading;
using System.Threading.Tasks;
using BookDB.Data;
using BookDB.Data.Sqlite;
using BookDB.Models.Configuration;
using BookDB.Models.Interfaces;
using BookDB.TestSupport;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace BookDB.Logic.Tests.Import;

/// <summary>The Readerware import's cases on SQLite, each in a library file of its own.</summary>
public sealed class SqliteReaderwareImportTests : ReaderwareImportCases
{
    private readonly string _databasePath = TestTemp.NewPath(".db");

    protected override async Task<ServiceProvider> CreateLibraryAsync(CancellationToken cancellationToken)
    {
        var connectionString = $"Data Source={_databasePath}";
        await new SqliteDbUpRunner(connectionString, NullLogger<DatabaseStartupService>.Instance, TestTemp.NewPath(".upgrade-copies"))
            .RunAsync(new Progress<(int applied, int total)>(), cancellationToken);
        var services = new ServiceCollection();
        services.AddSingleton<IDataChangeTracker, DataChangeTracker>();
        services.AddSingleton(new AppSettings { SqliteLibraryPath = _databasePath });
        services.AddSqliteProvider(connectionString);
        return services.BuildServiceProvider();
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        SqliteTestDatabase.Delete(_databasePath);
    }
}
