using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace BookDB.Data.Sqlite;

/// <summary>
/// The library's SQLite model: <c>UseSqlite</c> with <see cref="SqliteModelCustomizer"/>, which decides how
/// booleans and dates are stored. Every context on a SQLite library is built through here, tests included, so
/// no context reads or writes the file through a model other than the one the app ships.
/// </summary>
public static class SqliteDbContextOptionsBuilderExtensions
{
    public static DbContextOptionsBuilder UseBookDbSqlite(this DbContextOptionsBuilder options, string connectionString)
    {
        options.UseSqlite(connectionString);
        options.ReplaceService<IModelCustomizer, SqliteModelCustomizer>();
        return options;
    }

    public static DbContextOptionsBuilder UseBookDbSqlite(this DbContextOptionsBuilder options, DbConnection connection)
    {
        options.UseSqlite(connection);
        options.ReplaceService<IModelCustomizer, SqliteModelCustomizer>();
        return options;
    }

    public static DbContextOptionsBuilder<TContext> UseBookDbSqlite<TContext>(
        this DbContextOptionsBuilder<TContext> options, string connectionString)
        where TContext : DbContext
    {
        ((DbContextOptionsBuilder)options).UseBookDbSqlite(connectionString);
        return options;
    }

    public static DbContextOptionsBuilder<TContext> UseBookDbSqlite<TContext>(
        this DbContextOptionsBuilder<TContext> options, DbConnection connection)
        where TContext : DbContext
    {
        ((DbContextOptionsBuilder)options).UseBookDbSqlite(connection);
        return options;
    }
}
