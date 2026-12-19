using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using BookDB.Data;
using BookDB.Data.DbContexts;
using BookDB.Data.Sqlite;
using BookDB.Logic.Library;
using BookDB.Models.Configuration;
using BookDB.Models.Entities;
using BookDB.Models.Interfaces;
using BookDB.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace BookDB.Logic.Tests.Library;

/// <summary>The text normalization pass's cases on SQLite, each in a library file of its own, and the tables it reads.</summary>
public sealed class SqliteTextNormalizationTests : TextNormalizationCases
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

    [Fact]
    public void EveryTableWithText_IsRead_ButTheImages_WhoseOnlyTextIsTheirType()
    {
        var options = new DbContextOptionsBuilder<BookDbContext>().UseBookDbSqlite("Data Source=:memory:").Options;
        using var db = new BookDbContext(options);
        var withText = db.Model.GetEntityTypes()
            .Where(type => type.GetProperties().Any(property => property.ClrType == typeof(string) && !property.IsKey()))
            .ToArray();

        var skipped = Assert.Single(withText, type => !TextNormalizationPass.IsComposedHere(type));
        Assert.Equal(typeof(BookImage), skipped.ClrType);
        Assert.Equal(
            [nameof(BookImage.MimeType)],
            skipped.GetProperties().Where(property => property.ClrType == typeof(string)).Select(property => property.Name));
    }
}
