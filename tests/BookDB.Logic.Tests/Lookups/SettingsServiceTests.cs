using BookDB.Data.Sqlite;
using System;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using BookDB.Data.DbContexts;
using BookDB.Logic.Lookups;
using DbUp;
using Microsoft.EntityFrameworkCore;
using Xunit;
using BookDB.TestSupport;

namespace BookDB.Logic.Tests.Lookups;

public sealed class SettingsServiceTests : IDisposable
{
    private readonly string _dbPath;
    private readonly TestBookDbContextFactory _factory;
    private readonly ISettingsService _sut;

    public SettingsServiceTests()
    {
        _dbPath = Path.Combine(TestTemp.Root, $"bookdb_settings_test_{Guid.NewGuid():N}.db");
        var connectionString = $"Data Source={_dbPath}";

        var upgrader = SqliteExtensions.SqliteDatabase(DeployChanges.To, connectionString)
            .WithScriptsEmbeddedInAssembly(
                Assembly.GetAssembly(typeof(BookDB.Data.Sqlite.SqliteDbUpRunner))!,
                name => name.Contains(".Migrations."))
            .LogToNowhere()
            .Build();

        var result = upgrader.PerformUpgrade();
        if (!result.Successful)
            throw new InvalidOperationException($"DbUp migration failed: {result.Error}");

        var options = new DbContextOptionsBuilder<BookDbContext>()
            .UseBookDbSqlite(connectionString)
            .UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking)
            .Options;

        _factory = new TestBookDbContextFactory(options);
        var lookupService = new LookupService(_factory);
        _sut = lookupService;
    }

    public void Dispose()
    {
        SqliteTestDatabase.Delete(_dbPath);
    }

    [Fact]
    public async Task SetAsync_ThenGetAsync_ReturnsPersistedValue()
    {
        var ct = TestContext.Current.CancellationToken;

        await _sut.SetAsync("TestKey", "TestValue", ct);

        var result = await _sut.GetAsync("TestKey", ct);

        Assert.Equal("TestValue", result);
    }
}
