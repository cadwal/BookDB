using System;
using System.Threading;
using System.Threading.Tasks;
using BookDB.Data;
using BookDB.Data.DbContexts;
using BookDB.Data.Sqlite;
using BookDB.Logic.Books;
using BookDB.Models.Entities;
using BookDB.Models.Configuration;
using BookDB.Models.Interfaces;
using BookDB.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace BookDB.Logic.Tests.Books;

/// <summary>The book service's writes on SQLite, each case in a library file of its own.</summary>
public sealed class SqliteBookWriteTests : BookWriteCases, IAsyncDisposable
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

    /// <summary>V004 left a time of no recognised shape as it was, and the converter reads it leniently: the save's check
    /// compares the time read, not the stored text, so such a book still saves.</summary>
    [Fact]
    public async Task ABookWhoseTimeIsStoredInAnotherForm_IsSaved()
    {
        var factory = await CreateFactoryAsync(TestContext.Current.CancellationToken);
        var service = new BookService(factory);
        var added = await service.AddBookAsync(new Book { Title = "Timed in another form" }, TestContext.Current.CancellationToken);
        await using (var dbContext = await factory.CreateDbContextAsync(TestContext.Current.CancellationToken))
            await dbContext.Database.ExecuteSqlAsync(
                $"UPDATE Book SET Updated = '2024-01-02 03:04:05' WHERE BookId = {added.BookId}", TestContext.Current.CancellationToken);
        var copy = (await service.GetBookByIdAsync(added.BookId, TestContext.Current.CancellationToken))!.CopyOfColumns();

        copy.Subtitle = "Saved";
        await service.UpdateBookAsync(copy, TestContext.Current.CancellationToken);

        Assert.Equal("Saved", (await service.GetBookByIdAsync(added.BookId, TestContext.Current.CancellationToken))!.Subtitle);
    }

    public async ValueTask DisposeAsync()
    {
        if (_services is not null)
            await _services.DisposeAsync();
        SqliteTestDatabase.Delete(_databasePath);
    }
}
