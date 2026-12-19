using System;
using System.Reflection;
using System.Threading.Tasks;
using BookDB.Data.DbContexts;
using BookDB.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;
using BookDB.TestSupport;

namespace BookDB.Data.Tests;

public sealed class SqliteTestDbFixture : IAsyncLifetime
{
    private string? _tempDbPath;
    private DbContextOptions<BookDbContext>? _options;

    public string ConnectionString { get; private set; } = string.Empty;

    public ValueTask InitializeAsync()
    {
        _tempDbPath = TestTemp.NewPath(".db");
        ConnectionString = $"Data Source={_tempDbPath}";

        var upgrader = SqliteExtensions.SqliteDatabase(
                DbUp.DeployChanges.To,
                ConnectionString)
            .WithScriptsEmbeddedInAssembly(
                Assembly.GetAssembly(typeof(BookDB.Data.Sqlite.SqliteDbUpRunner))!,
                name => name.Contains(".Migrations."))
            .Build();

        upgrader.PerformUpgrade();

        _options = new DbContextOptionsBuilder<BookDbContext>()
            .UseBookDbSqlite(ConnectionString)
            .AddInterceptors(new SqlitePragmaInterceptor())
            .Options;

        return ValueTask.CompletedTask;
    }

    public BookDbContext CreateContext()
    {
        if (_options == null)
        {
            throw new InvalidOperationException("Fixture has not been initialized.");
        }

        return new BookDbContext(_options);
    }

    public ValueTask DisposeAsync()
    {
        if (_tempDbPath != null)
            SqliteTestDatabase.Delete(_tempDbPath);

        return ValueTask.CompletedTask;
    }
}
